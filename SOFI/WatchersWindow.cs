using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace SOFI;

/// <summary>
/// Janela aberta ao clicar nos olhinhos: mesma moldura do SOFI, sem engrenagem nem minimizar (só o X).
/// Mostra, em tempo real, quem está olhando para o cônjuge e para quem o cônjuge está olhando.
/// </summary>
public sealed class WatchersWindow : Window
{
    private const float W = 1106, H = 682;
    private readonly Plugin plugin;
    private Vector2 o; private float s;

    public WatchersWindow(Plugin p) : base("SOFI###SOFIWatchers",
        ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse |
        ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse)
    {
        plugin = p;
        SizeCondition = ImGuiCond.Always;
        Position = new Vector2(200, 160); PositionCondition = ImGuiCond.FirstUseEver;
    }

    public override void PreDraw()
    {
        Size = new Vector2(W, H) * plugin.Config.WindowScale;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
    }

    public override void PostDraw() => ImGui.PopStyleVar(3);

    private Vector2 P(float x, float y) => o + new Vector2(x, y) * s;

    public override void Draw()
    {
        var cfg = plugin.Config; var sp = plugin.Spouse;
        s = cfg.WindowScale; o = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();

        var bg = Res.Get("ui_frame_x.png").GetWrapOrEmpty();
        dl.AddImage(bg.Handle, o, o + new Vector2(W, H) * s);

        // X (fechar) — mesma posição da janela principal
        ImGui.SetCursorScreenPos(P(1032, 26));
        ImGui.InvisibleButton("##wclose", new Vector2(40, 40) * s);
        if (ImGui.IsItemHovered())
            dl.AddCircleFilled(P(1052, 46), 20 * s, ImGui.ColorConvertFloat4ToU32(new Vector4(1, 1, 1, .18f)), 24);
        if (ImGui.IsItemClicked()) { IsOpen = false; return; }

        var red = new Vector4(.86f, .16f, .26f, 1f); var violet = new Vector4(.50f, .22f, .78f, 1f);
        ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(.30f, .14f, .14f, 1));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0, 0, 0, 0));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(4, 4));
        ImGui.SetCursorScreenPos(P(488, 108));
        if (ImGui.BeginChild("##watch", new Vector2(555, 405) * s, false))
        {
            ImGui.SetWindowFontScale(Math.Clamp(s * 1.35f, .85f, 1.6f));
            ImGui.TextColored(new Vector4(.7f, .2f, .3f, 1), "♥ " + Loc.T("jealousy"));
            ImGui.Separator(); ImGui.Spacing();

            if (sp.Source != SpouseSource.Nearby)
                ImGui.TextWrapped(Loc.T("status_unknown"));
            else
            {
                // 1) quem está olhando para o cônjuge
                ImGui.TextColored(red, Loc.T("watchers_some"));
                if (sp.Watchers.Count == 0) ImGui.TextDisabled("— " + Loc.T("watchers_none"));
                foreach (var name in sp.Watchers)
                { ImGui.PushStyleColor(ImGuiCol.Text, red); ImGui.BulletText(name); ImGui.PopStyleColor(); }

                ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();

                // 2) para quem o cônjuge está olhando
                ImGui.TextColored(violet, Loc.T("spouse_looking"));
                if (sp.SpouseLookingAt == null) ImGui.TextDisabled("— " + Loc.T("spouse_looking_none"));
                else { ImGui.PushStyleColor(ImGuiCol.Text, violet); ImGui.BulletText(sp.SpouseLookingAt); ImGui.PopStyleColor(); }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(2);
    }
}
