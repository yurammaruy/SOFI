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
    //   pixel do mapa = (mundo + offset) * (sizeFactor/100) + 1024            (mapa de 2048 px)
    //   Modo ABSOLUTO : tela = ScreenX/Y da imagem do mapa + pixel * escala
    //   Modo ÂNCORA   : tela = centro da seta do jogador + (pixel − pixel do jogador) * escala
    //   AUTO          : usa o absoluto; se ele discordar da seta do jogador, usa a âncora.
    // ------------------------------------------------------------------
    /// <summary>/sofi debug: 0 desligado · 1 auto · 2 absoluto · 3 âncora. Com debug ligado o pin vai sobre VOCÊ.</summary>
    public int DebugMode { get; set; }
    public string LastInfo { get; private set; } = "";

    private struct MapProj
    {
        public Vector2 Pin, ClipMin, ClipMax, PlayerAbs, Cone;
        public bool HasCone;
        public float Scale;
    }

    private static Vector2 PxOf(Vector3 v, float offX, float offY, float sc) =>
        new((v.X + offX) * sc + 1024f, (v.Z + offY) * sc + 1024f);

    private bool Project(Vector3 world, out MapProj r)
    {
        r = default;
        var me = Plugin.Objects.LocalPlayer;
        if (me == null) return false;
        var ptr = Plugin.GameGui.GetAddonByName("AreaMap");
        if (ptr.Address == nint.Zero) { LastInfo = "AreaMap não encontrado"; return false; }
        var addon = (AddonAreaMap*)ptr.Address;
        if (!addon->IsVisible || addon->RootNode == null) { LastInfo = "mapa fechado"; return false; }
        var comp = addon->ComponentMap;
        if (comp == null || comp->BaseMapImage == null) { LastInfo = "sem imagem do mapa"; return false; }
        var agent = AgentMap.Instance();
        if (agent == null) return false;
        if (agent->SelectedMapId != Plugin.ClientState.MapId)
        { LastInfo = $"mapa aberto ({agent->SelectedMapId}) não é o da sua área ({Plugin.ClientState.MapId})"; return false; }

        float sc = agent->SelectedMapSizeFactor / 100f, offX = agent->SelectedOffsetX, offY = agent->SelectedOffsetY;
        var node = (AtkResNode*)comp->BaseMapImage;
        float kx = node->Transform.M11, ky = node->Transform.M22, nw = node->Width, nh = node->Height;
        if (nw <= 0 || nh <= 0 || kx == 0 || ky == 0) { LastInfo = "geometria inválida"; return false; }
        var k = new Vector2(kx * nw / 2048f, ky * nh / 2048f);           // pixels de tela por pixel de mapa
        var origin = new Vector2(node->ScreenX, node->ScreenY);

        var mePx = PxOf(me.Position, offX, offY, sc);
        var wPx = PxOf(world, offX, offY, sc);
        r.Scale = addon->Scale;
        r.PlayerAbs = origin + mePx * k;

        if (comp->PlayerCone != null)
        {
            var c = (AtkResNode*)comp->PlayerCone;
            float cw = c->Width * c->Transform.M11, ch = c->Height * c->Transform.M22;
            if (cw > 0 && ch > 0) { r.Cone = new Vector2(c->ScreenX + cw / 2, c->ScreenY + ch / 2); r.HasCone = true; }
        }

        int mode = config.MapPinMode;
        bool useCone = mode switch
        {
            1 => false,
            2 => r.HasCone,
            _ => r.HasCone && Vector2.Distance(r.PlayerAbs, r.Cone) > 40f * MathF.Max(r.Scale, .8f),
        };
        r.Pin = useCone ? r.Cone + (wPx - mePx) * k : origin + wPx * k;

        // recorte = área da janela do mapa
        float aw = addon->RootNode->Width * addon->Scale, ah = addon->RootNode->Height * addon->Scale;
        r.ClipMin = new Vector2(addon->X, addon->Y); r.ClipMax = r.ClipMin + new Vector2(aw, ah);

        LastInfo = $"modo={(useCone ? "âncora" : "absoluto")} (config {mode}) mapa={agent->SelectedMapId} sf={agent->SelectedMapSizeFactor} " +
                   $"nó={nw:F0}x{nh:F0} k=({k.X:F3},{k.Y:F3}) jogadorAbs=({r.PlayerAbs.X:F0},{r.PlayerAbs.Y:F0}) " +
                   $"seta=({(r.HasCone ? r.Cone.X.ToString("F0") : "-")},{(r.HasCone ? r.Cone.Y.ToString("F0") : "-")}) pin=({r.Pin.X:F0},{r.Pin.Y:F0})";
        return true;
    }

    private void DrawGameMapPin()
    {
        var me = Plugin.Objects.LocalPlayer;
        if (me == null) return;
        bool dbg = DebugMode > 0;
        if (!dbg && (!config.Tracking || !config.ShowMapPin || spouse.Source is not (SpouseSource.Nearby or SpouseSource.Party))) return;
        if (!Project(dbg ? me.Position : spouse.Position, out var r)) return;

        var tex = Res.Get("map_marker.png").GetWrapOrEmpty();
        var dl = ImGui.GetBackgroundDrawList();
        float ui = MathF.Max(r.Scale, .8f);
        float size = 34f * ui;
        float t = .5f + .5f * MathF.Sin((float)ImGui.GetTime() * 3f);

        dl.PushClipRect(r.ClipMin, r.ClipMax, true);
        dl.AddCircle(r.Pin, (5f + 9f * t) * ui, ImGui.ColorConvertFloat4ToU32(new Vector4(1f, .35f, .5f, 1f - t)), 24, 2f);
        dl.AddImage(tex.Handle, r.Pin - new Vector2(size / 2, size), r.Pin + new Vector2(size / 2, 0));
        if (dbg)   // verde = posição "absoluta" do jogador · laranja = centro da seta/cone do jogo
        {
            dl.AddCircleFilled(r.PlayerAbs, 4f * ui, ImGui.ColorConvertFloat4ToU32(new Vector4(.1f, .9f, .2f, 1)), 12);
            if (r.HasCone) dl.AddCircleFilled(r.Cone, 4f * ui, ImGui.ColorConvertFloat4ToU32(new Vector4(1f, .55f, 0f, 1)), 12);
        }
        dl.PopClipRect();

        var mouse = ImGui.GetMousePos();
        bool inClip = mouse.X >= r.ClipMin.X && mouse.X <= r.ClipMax.X && mouse.Y >= r.ClipMin.Y && mouse.Y <= r.ClipMax.Y;
        if (inClip && Vector2.Distance(mouse, r.Pin - new Vector2(0, size / 2)) < size / 2 && !ImGui.GetIO().WantCaptureMouse)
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
