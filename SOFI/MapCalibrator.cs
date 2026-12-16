using System;
using System.Collections.Generic;
using System.Numerics;

namespace SOFI;

/// <summary>
/// Descobre, em tempo real, como o mapa do jogo converte "pixel do mapa" em "pixel da tela" — sem depender de suposições
/// sobre a estrutura interna da janela. O jogo informa a coordenada do mapa sob o mouse (AddonAreaMap.MouseCoords)
/// e o ImGui informa onde o mouse está na tela; com algumas amostras resolvemos:
///      tela = origemDoNó + delta + pixelDoMapa * k
/// (origemDoNó acompanha o arrasto do mapa; k acompanha o zoom). Cada nível de zoom tem sua própria calibração.
/// </summary>
internal sealed class MapCalibrator
{
    private struct Sample { public Vector2 X, Y; }   // X = pixel do mapa · Y = tela − origem do nó

    private readonly Dictionary<string, List<Sample>> all = new();
    private List<Sample> cur = new();
    private string? curKey;
    private Vector2 lastCoord = new(-1, -1), lastMouse = new(-9999, -9999);
    private int rejects;

    public bool Calibrated { get; private set; }
    public float K { get; private set; }
    public Vector2 Delta { get; private set; }
    public float Rms { get; private set; }
    public int Count => cur.Count;

    /// <summary>Escolhe a calibração do zoom/tamanho atual da janela.</summary>
    public void Select(string key)
    {
        if (key == curKey) return;
        curKey = key;
        if (!all.TryGetValue(key, out var list)) all[key] = list = new List<Sample>();
        cur = list; rejects = 0;
        Solve();
    }

    /// <summary>Adiciona uma amostra (só quando o jogo e o mouse trouxeram dado novo).</summary>
    public void Add(Vector2 mapPx, Vector2 mouseScreen, Vector2 nodeScreen, Vector2 coordRaw)
    {
        if (coordRaw == lastCoord || Vector2.Distance(mouseScreen, lastMouse) < 2f) return;
        lastCoord = coordRaw; lastMouse = mouseScreen;

        var s = new Sample { X = mapPx, Y = mouseScreen - nodeScreen };
        if (Calibrated && Vector2.Distance(Delta + s.X * K, s.Y) > 14f)          // amostra incoerente (ex.: dado velho)
        {
            if (++rejects > 8) { cur.Clear(); rejects = 0; Solve(); }
            return;
        }
        rejects = 0;
        cur.Add(s);
        if (cur.Count > 40) cur.RemoveAt(0);
        Solve();
    }

    private void Solve()
    {
        Calibrated = false;
        if (cur.Count < 3) return;

        Vector2 mx = Vector2.Zero, my = Vector2.Zero;
        foreach (var s in cur) { mx += s.X; my += s.Y; }
        mx /= cur.Count; my /= cur.Count;

        double sxx = 0, sxy = 0;
        foreach (var s in cur) { var dx = s.X - mx; var dy = s.Y - my; sxx += dx.LengthSquared(); sxy += Vector2.Dot(dx, dy); }
        if (sxx < 120.0 * 120.0) return;                                         // amostras muito juntas: ainda não dá para resolver

        float k = (float)(sxy / sxx);
        if (!(k > 0.01f && k < 20f)) { cur.Clear(); return; }
        var delta = my - k * mx;

        double err = 0;
        foreach (var s in cur) err += Vector2.DistanceSquared(delta + s.X * k, s.Y);
        float rms = (float)Math.Sqrt(err / cur.Count);
        if (rms > 8f) { cur.RemoveRange(0, cur.Count / 2); return; }             // dados ruins: recomeça com metade

        K = k; Delta = delta; Rms = rms; Calibrated = true;
    }
}
