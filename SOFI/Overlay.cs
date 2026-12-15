using System;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;

namespace SOFI;

/// <summary>Desenha a "asa" (marcador do cônjuge) sobre ele no mundo; na borda da tela se estiver fora de vista.</summary>
public sealed class Overlay : IDisposable
{
    private readonly Configuration config;
    private readonly SpouseService spouse;
    public Overlay(Configuration c, SpouseService s) { config = c; spouse = s; }

    public void Draw()
    {
        if (!config.Tracking || !config.ShowWorldMarker || spouse.Source is not (SpouseSource.Nearby or SpouseSource.Party)) return;

        var tex = Res.Get("map_marker.png").GetWrapOrEmpty();
        var dl = ImGui.GetBackgroundDrawList();
        var vp = ImGui.GetMainViewport();
        const float size = 48f;

        var head = spouse.Position + new Vector3(0, 2.4f, 0);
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

        var tl = sp - new Vector2(size / 2, size / 2);
        dl.AddImage(tex.Handle, tl, tl + new Vector2(size, size));
        var label = $"{spouse.Distance:F0}y";
        dl.AddText(sp + new Vector2(-ImGui.CalcTextSize(label).X / 2, size / 2 + 2), 0xFFFFFFFF, label);
    }

    public void Dispose() { }
}

/// <summary>Carrega PNGs da pasta Resources do plugin.</summary>
internal static class Res
{
    public static ISharedImmediateTexture Get(string file) =>
        Plugin.Textures.GetFromFile(Path.Combine(Plugin.PluginInterface.AssemblyLocation.DirectoryName!, "Resources", file));
}
