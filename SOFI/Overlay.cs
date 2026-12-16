using System;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace SOFI;

/// <summary>Desenha o pin de coração (marcador do cônjuge) sobre ele no mundo; na borda da tela se estiver fora de vista.</summary>
public sealed unsafe class Overlay : IDisposable
{
    private readonly Configuration config;
    private readonly SpouseService spouse;
    public Overlay(Configuration c, SpouseService s) { config = c; spouse = s; }

    public void Draw()
    {
        if (Plugin.GameGui.GameUiHidden) return;
        DrawHudEyes();
        DrawGameMapPin();
        DrawWorldMarker();
    }

    // Posição dos olhinhos relativa ao addon do minimapa (_NaviMap), medida no HUD layout:
    // caixa vermelha = (68.9% da largura, 77% da altura), tamanho 16,3% x 9,3% do addon.
    private const float EyeFx = 0.689f, EyeFy = 0.770f, EyeFw = 0.163f;

    /// <summary>Clique nos olhinhos → abre a janela com os nomes (ver WatchersWindow).</summary>
    public Action? OnEyesClick { get; set; }

    /// <summary>Olhinhos perto do minimapa: fechados normalmente, abertos quando alguém olha para o cônjuge (ou ele para alguém).</summary>
    private void DrawHudEyes()
    {
        if (!config.ShowHudEyes || !config.JealousyEnabled || string.IsNullOrWhiteSpace(config.SpouseName)) return;

        var addonPtr = Plugin.GameGui.GetAddonByName("_NaviMap");
        if (addonPtr.Address == nint.Zero) return;
        var addon = (AtkUnitBase*)addonPtr.Address;
        if (!addon->IsVisible || addon->RootNode == null) return;

        float w = addon->RootNode->Width * addon->Scale, h = addon->RootNode->Height * addon->Scale;
        bool watchersNow = spouse.Watchers.Count > 0;
        bool looksAway = config.EyesWhenSpouseLooks && spouse.SpouseLookingAt != null;
        bool open = watchersNow || looksAway;
        float tt = (float)ImGui.GetTime();
        float pulse = open ? 1f + 0.07f * MathF.Sin(tt * 7f) : 1f;

        float ew = w * EyeFw * config.EyesScale, eh = ew * 146f / 256f;
        var center = new Vector2(addon->X + w * (EyeFx + EyeFw / 2) + config.EyesOffsetX,
                                 addon->Y + h * EyeFy + eh / 2 + config.EyesOffsetY);
        var size = new Vector2(ew, eh); var pad = new Vector2(4, 4);
        var min = center - size / 2;

        // Janela do ImGui transparente sobre os olhinhos: é ela que recebe o clique (o jogo não "rouba" o mouse)
        ImGui.SetNextWindowPos(min - pad);
        ImGui.SetNextWindowSize(size + pad * 2);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove |
                                       ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;
        if (ImGui.Begin("##SOFIEyes", flags))
        {
            var dl = ImGui.GetWindowDrawList();
            var tex = Res.Get(open ? "eyes_open.png" : "eyes_closed.png").GetWrapOrEmpty();
            var half = size * pulse / 2;
            dl.AddImage(tex.Handle, center - half, center + half);
            if (open)   // contorno pulsando: vermelho = alguém olha para o cônjuge · roxo = o cônjuge olha para outra pessoa
            {
                float al = .45f + .45f * MathF.Sin(tt * 7f);
                var ring = watchersNow ? new Vector4(.86f, .16f, .26f, al) : new Vector4(.50f, .22f, .78f, al);
                dl.AddRect(center - half - new Vector2(2, 2), center + half + new Vector2(2, 2),
                    ImGui.ColorConvertFloat4ToU32(ring), 8f, ImDrawFlags.RoundCornersAll, 2f);
            }
            ImGui.SetCursorScreenPos(min - pad);
            if (ImGui.InvisibleButton("##SOFIEyesBtn", size + pad * 2)) OnEyesClick?.Invoke();
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(Loc.T("eyes_hint"));
        }
        ImGui.End();
        ImGui.PopStyleVar(3);
    }

    // ------------------------------------------------------------------
    // PIN NO MAPA DO JOGO (janela "AreaMap")
    //   pixel do mapa = (mundo + offset) * (sizeFactor/100) + 1024               (mapa de 2048 px)
    //   tela          = origem do nó da imagem do mapa + delta + pixel * k
    //   k e delta são APRENDIDOS com o cursor (MapCalibrator); antes disso o pin aparece semitransparente (estimado).
    // ------------------------------------------------------------------
    /// <summary>/sofi debug: liga/desliga. Com debug ligado o pin vai sobre VOCÊ (a seta do jogo) para conferir o alinhamento.</summary>
    public int DebugMode { get; set; }
    public string LastInfo { get; private set; } = "";
    private readonly MapCalibrator cal = new();
    private string lastReported = ""; private DateTime nextReport = DateTime.MinValue;

    private struct MapView
    {
        public Vector2 Origin, ClipMin, ClipMax, MouseCoord;
        public float KFallback, UiScale, MapScale, Sc, OffX, OffY;
        public string Key;
    }

    private static Vector2 PxOf(Vector3 v, float offX, float offY, float sc) =>
        new((v.X + offX) * sc + 1024f, (v.Z + offY) * sc + 1024f);

    private static Vector2 CoordToPx(Vector2 c, float sc) =>
        new((c.X - 1f) * 2048f * sc / 41f, (c.Y - 1f) * 2048f * sc / 41f);

    /// <summary>Lê a janela de mapa. closed=true → mapa fechado (nada a fazer, sem aviso).</summary>
    private bool TryGetView(out MapView v, out bool closed, out string reason)
    {
        v = default; closed = false; reason = "";
        var ptr = Plugin.GameGui.GetAddonByName("AreaMap");
        if (ptr.Address == nint.Zero) { closed = true; return false; }
        var addon = (AddonAreaMap*)ptr.Address;
        if (!addon->IsVisible || addon->RootNode == null) { closed = true; return false; }
        var comp = addon->ComponentMap;
        if (comp == null || comp->BaseMapImage == null) { reason = "sem imagem do mapa"; return false; }
        var agent = AgentMap.Instance();
        if (agent == null) { reason = "agente do mapa indisponível"; return false; }
        if (agent->SelectedMapId != Plugin.ClientState.MapId)
        { reason = "o mapa aberto não é o da sua área"; return false; }

        var node = (AtkResNode*)comp->BaseMapImage;
        float ui = MathF.Max(addon->Scale, .01f);
        v.UiScale = ui;
        v.MapScale = comp->MapScale;
        v.Sc = agent->SelectedMapSizeFactor / 100f;
        v.OffX = agent->SelectedOffsetX; v.OffY = agent->SelectedOffsetY;
        v.Origin = new Vector2(node->ScreenX, node->ScreenY);

        // estimativa inicial de k (antes da calibração)
        float kt = node->Transform.M11 > 0 && node->Width > 0 ? node->Transform.M11 * node->Width / 2048f : 0f;
        v.KFallback = kt > 0 ? kt : MathF.Max(comp->MapScale, .01f) * ui;

        float aw = addon->RootNode->Width * ui, ah = addon->RootNode->Height * ui;
        v.ClipMin = new Vector2(addon->X, addon->Y); v.ClipMax = v.ClipMin + new Vector2(aw, ah);
        v.MouseCoord = new Vector2(addon->MouseXInteger + addon->MouseXDecimal / 100f, addon->MouseYInteger + addon->MouseYDecimal / 100f);
        v.Key = $"{agent->SelectedMapId}|{comp->MapScale:F3}|{ui:F3}|{aw:F0}x{ah:F0}";
        return true;
    }

    private void Report(string text)
    {
        if (text == lastReported && DateTime.UtcNow < nextReport) return;
        lastReported = text; nextReport = DateTime.UtcNow.AddSeconds(20);
        Plugin.Chat.PrintError("[SOFI] " + Loc.T("pin_unavailable", text));
    }

    private static void StatusText(ImDrawListPtr dl, MapView v, string text)
    {
        var pos = v.ClipMin + new Vector2(14, 46) * MathF.Max(v.UiScale, .8f);
        dl.PushClipRect(v.ClipMin, v.ClipMax, true);
        dl.AddText(pos + new Vector2(1, 1), ImGui.ColorConvertFloat4ToU32(new Vector4(0, 0, 0, .8f)), text);
        dl.AddText(pos, ImGui.ColorConvertFloat4ToU32(new Vector4(1f, .82f, .88f, 1f)), text);
        dl.PopClipRect();
    }

    private void DrawGameMapPin()
    {
        var me = Plugin.Objects.LocalPlayer;
        if (me == null) return;
        bool dbg = DebugMode > 0;
        if (!dbg && !(config.Tracking && config.ShowMapPin)) return;

        if (!TryGetView(out var v, out var closed, out var reason))
        {
            if (!closed) { LastInfo = reason; Report(reason); }
            else LastInfo = "mapa fechado";
            return;
        }

        var dl = ImGui.GetBackgroundDrawList();

        // 1) calibração com o cursor: o jogo diz a coordenada do mapa sob o mouse; o ImGui diz onde o mouse está na tela
        cal.Select(v.Key);
        var mouse = ImGui.GetMousePos();
        bool inside = mouse.X >= v.ClipMin.X && mouse.X <= v.ClipMax.X && mouse.Y >= v.ClipMin.Y && mouse.Y <= v.ClipMax.Y;
        if (inside && !ImGui.GetIO().WantCaptureMouse && v.MouseCoord.X > 0.5f && v.MouseCoord.Y > 0.5f)
            cal.Add(CoordToPx(v.MouseCoord, v.Sc), mouse, v.Origin, v.MouseCoord);

        // 2) só há onde colocar o pin se o cônjuge está perto ou no grupo (limite do jogo)
        bool hasTarget = dbg || spouse.Source is SpouseSource.Nearby or SpouseSource.Party;
        if (!hasTarget)
        {
            LastInfo = "cônjuge não está perto nem no grupo";
            StatusText(dl, v, Loc.T("pin_need_near"));
            return;
        }

        // 3) posição do pin na tela
        var world = dbg ? me.Position : spouse.Position;
        var p = PxOf(world, v.OffX, v.OffY, v.Sc);
        bool ok = cal.Calibrated;
        float k; Vector2 delta;
        if (ok)
        {
            k = cal.K; delta = cal.Delta;
            float ratio = k / MathF.Max(v.MapScale * v.UiScale, .0001f);
            if (MathF.Abs(ratio - config.MapKRatio) > .01f * ratio) { config.MapKRatio = ratio; config.Save(); }
        }
        else
        {
            k = config.MapKRatio > 0 ? config.MapKRatio * v.MapScale * v.UiScale : v.KFallback; delta = Vector2.Zero;
        }
        var pin = v.Origin + delta + p * k;

        LastInfo = $"calibrado={ok} amostras={cal.Count} k={k:F3} (estimado {v.KFallback:F3}) delta=({delta.X:F1},{delta.Y:F1}) rms={cal.Rms:F1} " +
                   $"nó=({v.Origin.X:F0},{v.Origin.Y:F0}) px=({p.X:F0},{p.Y:F0}) pin=({pin.X:F0},{pin.Y:F0}) fonte={spouse.Source}";

        var tex = Res.Get("map_marker.png").GetWrapOrEmpty();
        float uis = MathF.Max(v.UiScale, .8f), size = 34f * uis;
        float t = .5f + .5f * MathF.Sin((float)ImGui.GetTime() * 3f);
        float a = ok ? 1f : .55f;

        dl.PushClipRect(v.ClipMin, v.ClipMax, true);
        dl.AddCircle(pin, (5f + 9f * t) * uis, ImGui.ColorConvertFloat4ToU32(new Vector4(1f, .35f, .5f, (1f - t) * a)), 24, 2f);
        dl.AddImage(tex.Handle, pin - new Vector2(size / 2, size), pin + new Vector2(size / 2, 0), Vector2.Zero, Vector2.One,
                    ImGui.ColorConvertFloat4ToU32(new Vector4(1, 1, 1, a)));
        dl.PopClipRect();
        if (!ok) StatusText(dl, v, Loc.T("pin_calibrating"));

        bool hoverPin = inside && Vector2.Distance(mouse, pin - new Vector2(0, size / 2)) < size / 2;
        if (hoverPin && !ImGui.GetIO().WantCaptureMouse)
            ImGui.SetTooltip(dbg ? Loc.T("map_player") : $"{config.SpouseName} · {spouse.Distance:F0}y");
    }

    private void DrawWorldMarker()
    {
        if (!config.Tracking || !config.ShowWorldPin || spouse.Source is not (SpouseSource.Nearby or SpouseSource.Party)) return;

        var tex = Res.Get("map_marker.png").GetWrapOrEmpty();
        var dl = ImGui.GetBackgroundDrawList();
        var vp = ImGui.GetMainViewport();
        const float size = 48f;

        var head = spouse.Position + new Vector3(0, 2.3f, 0);
        bool onScreen = Plugin.GameGui.WorldToScreen(head, out var sp);
        var center = vp.Pos + vp.Size / 2;

        if (!onScreen || sp.X < vp.Pos.X || sp.Y < vp.Pos.Y || sp.X > vp.Pos.X + vp.Size.X || sp.Y > vp.Pos.Y + vp.Size.Y)
        {
            // fora da tela: prende o marcador na borda, apontando na direção do cônjuge
            var dir = onScreen ? sp - center : -(sp - center);
            if (dir.LengthSquared() < 1) dir = new Vector2(0, -1);
            dir = Vector2.Normalize(dir);
            float k = MathF.Min((vp.Size.X / 2 - 60) / MathF.Max(MathF.Abs(dir.X), 0.001f),
                                (vp.Size.Y / 2 - 60) / MathF.Max(MathF.Abs(dir.Y), 0.001f));
            sp = center + dir * k;
        }

        var tl = sp - new Vector2(size / 2, size);   // a ponta do pin aponta para o cônjuge
        dl.AddImage(tex.Handle, tl, tl + new Vector2(size, size));
        var label = $"{spouse.Distance:F0}y";
        dl.AddText(sp + new Vector2(-ImGui.CalcTextSize(label).X / 2, 2), 0xFFFFFFFF, label);
    }

    public void Dispose() { }
}

/// <summary>Carrega PNGs da pasta Resources do plugin.</summary>
internal static class Res
{
    public static ISharedImmediateTexture Get(string file) =>
        Plugin.Textures.GetFromFile(Path.Combine(Plugin.PluginInterface.AssemblyLocation.DirectoryName!, "Resources", file));
}
