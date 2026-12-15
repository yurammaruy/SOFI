using System;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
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
        DrawWorldMarker();
    }

    // Posição dos olhinhos relativa ao addon do minimapa (_NaviMap), medida no HUD layout:
    // caixa vermelha = (68.9% da largura, 77% da altura), tamanho 16,3% x 9,3% do addon.
    private const float EyeFx = 0.689f, EyeFy = 0.770f, EyeFw = 0.163f;

    /// <summary>Olhinhos perto do minimapa: fechados normalmente, abertos quando alguém olha para o cônjuge.</summary>
    private void DrawHudEyes()
    {
        if (!config.ShowHudEyes || !config.JealousyEnabled || string.IsNullOrWhiteSpace(config.SpouseName)) return;

        var addonPtr = Plugin.GameGui.GetAddonByName("_NaviMap");
        if (addonPtr.Address == nint.Zero) return;
        var addon = (AtkUnitBase*)addonPtr.Address;
        if (!addon->IsVisible || addon->RootNode == null) return;

        float w = addon->RootNode->Width * addon->Scale, h = addon->RootNode->Height * addon->Scale;
        bool watching = spouse.Watchers.Count > 0;
        float pulse = watching ? 1f + 0.07f * MathF.Sin((float)ImGui.GetTime() * 7f) : 1f;

        float ew = w * EyeFw * config.EyesScale * pulse, eh = ew * 146f / 256f;
        var center = new Vector2(addon->X + w * (EyeFx + EyeFw / 2) + config.EyesOffsetX,
                                 addon->Y + h * EyeFy + eh / 2 + config.EyesOffsetY);
        var min = center - new Vector2(ew, eh) / 2; var max = center + new Vector2(ew, eh) / 2;

        var tex = Res.Get(watching ? "eyes_open.png" : "eyes_closed.png").GetWrapOrEmpty();
        var dl = ImGui.GetBackgroundDrawList();
        dl.AddImage(tex.Handle, min, max);

        if (ImGui.IsMouseHoveringRect(min, max) && !ImGui.GetIO().WantCaptureMouse)
            ImGui.SetTooltip(watching ? Loc.T("watchers_some") + "\n" + string.Join("\n", spouse.Watchers) : Loc.T("watchers_none"));
    }

    private void DrawWorldMarker()
    {
        if (!config.Tracking || !config.ShowWorldMarker || spouse.Source is not (SpouseSource.Nearby or SpouseSource.Party)) return;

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
