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


    // ------------------------------------------------------------------
    // PIN NO MAPA DO JOGO (janela "AreaMap")
    // O jogo expõe a imagem do mapa (AtkComponentMap.BaseMapImage) com posição/escala na tela.
    // pixel do mapa = (mundo + offset) * (sizeFactor/100) + 1024   (mapa de 2048 px)
    // tela = nó.ScreenX/Y + (pixel / 2048) * nó.Width/Height * escala global do nó
    // ------------------------------------------------------------------
    /// <summary>/sofi debug: desenha o pin sobre VOCÊ (a seta do jogo) para conferir o alinhamento.</summary>
    public bool DebugUsePlayer { get; set; }
    public string LastInfo { get; private set; } = "";

    private struct MapProj { public Vector2 Pin, ClipMin, ClipMax; public bool HasClip; public float Scale; }

    private bool Project(Vector3 world, out MapProj r)
    {
        r = default;
        var ptr = Plugin.GameGui.GetAddonByName("AreaMap");
        if (ptr.Address == nint.Zero) { LastInfo = "AreaMap não encontrado"; return false; }
        var addon = (AddonAreaMap*)ptr.Address;
        if (!addon->IsVisible) { LastInfo = "mapa fechado"; return false; }
        var comp = addon->ComponentMap;
        if (comp == null || comp->BaseMapImage == null) { LastInfo = "sem imagem do mapa"; return false; }
        var agent = AgentMap.Instance();
        if (agent == null) return false;
        if (agent->SelectedMapId != Plugin.ClientState.MapId) { LastInfo = $"mapa aberto ({agent->SelectedMapId}) não é o da sua área ({Plugin.ClientState.MapId})"; return false; }

        float sc = agent->SelectedMapSizeFactor / 100f;
        var px = new Vector2((world.X + agent->SelectedOffsetX) * sc + 1024f, (world.Z + agent->SelectedOffsetY) * sc + 1024f);

        var node = (AtkResNode*)comp->BaseMapImage;
        float kx = node->Transform.M11, ky = node->Transform.M22, w = node->Width, h = node->Height;
        if (w <= 0 || h <= 0 || kx == 0 || ky == 0) { LastInfo = "geometria inválida"; return false; }

        r.Pin = new Vector2(node->ScreenX + px.X / 2048f * w * kx, node->ScreenY + px.Y / 2048f * h * ky);
        r.Scale = addon->Scale;
        if (comp->MapFrameImage != null)
        {
            var f = (AtkResNode*)comp->MapFrameImage;
            if (f->Width > 0 && f->Height > 0)
            {
                r.ClipMin = new Vector2(f->ScreenX, f->ScreenY);
                r.ClipMax = r.ClipMin + new Vector2(f->Width * f->Transform.M11, f->Height * f->Transform.M22);
                r.HasClip = r.ClipMax.X > r.ClipMin.X && r.ClipMax.Y > r.ClipMin.Y;
            }
        }
        LastInfo = $"mapa {agent->SelectedMapId} sf={agent->SelectedMapSizeFactor} off=({agent->SelectedOffsetX},{agent->SelectedOffsetY}) " +
                   $"px=({px.X:F0},{px.Y:F0}) nó={w:F0}x{h:F0} k=({kx:F2},{ky:F2}) tela=({node->ScreenX:F0},{node->ScreenY:F0}) pin=({r.Pin.X:F0},{r.Pin.Y:F0})";
        return true;
    }

    private void DrawGameMapPin()
    {
        var me = Plugin.Objects.LocalPlayer;
        if (me == null) return;
        if (!DebugUsePlayer && (!config.Tracking || !config.ShowMapPin || spouse.Source is not (SpouseSource.Nearby or SpouseSource.Party))) return;
        if (!Project(DebugUsePlayer ? me.Position : spouse.Position, out var r)) return;

        var tex = Res.Get("map_marker.png").GetWrapOrEmpty();
        var dl = ImGui.GetBackgroundDrawList();
        float size = 34f * MathF.Max(r.Scale, .8f);
        float t = .5f + .5f * MathF.Sin((float)ImGui.GetTime() * 3f);

        if (r.HasClip) dl.PushClipRect(r.ClipMin, r.ClipMax, true);
        // anel pulsando na base + pin com a ponta exatamente na posição do cônjuge
        dl.AddCircle(r.Pin, (5f + 9f * t) * MathF.Max(r.Scale, .8f),
            ImGui.ColorConvertFloat4ToU32(new Vector4(1f, .35f, .5f, 1f - t)), 24, 2f);
        dl.AddImage(tex.Handle, r.Pin - new Vector2(size / 2, size), r.Pin + new Vector2(size / 2, 0));
        if (r.HasClip) dl.PopClipRect();

        var mouse = ImGui.GetMousePos();
        bool inClip = !r.HasClip || (mouse.X >= r.ClipMin.X && mouse.X <= r.ClipMax.X && mouse.Y >= r.ClipMin.Y && mouse.Y <= r.ClipMax.Y);
        if (inClip && Vector2.Distance(mouse, r.Pin - new Vector2(0, size / 2)) < size / 2 && !ImGui.GetIO().WantCaptureMouse)
            ImGui.SetTooltip(DebugUsePlayer ? Loc.T("map_player") : $"{config.SpouseName} · {spouse.Distance:F0}y");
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
