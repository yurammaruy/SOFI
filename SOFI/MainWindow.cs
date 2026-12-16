using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Windowing;

namespace SOFI;

/// <summary>
/// Janela "skin" do SOFI. Os PNGs (ui_main / ui_frame) têm 1106x682; todas as coordenadas abaixo
/// estão nesse espaço de design e são multiplicadas por Config.WindowScale.
/// </summary>
public sealed class MainWindow : Window
{
    private const float W = 1106, H = 682, MiniSize = 72;

    // retângulos dos 4 botões (x, y, w, h) no espaço de design
    private static readonly (float X, float Y, float W, float H)[] Btn =
    {
        (456, 259, 297, 141),   // 0 localizar / acompanhar
        (766, 259, 295, 141),   // 1 teleportar
        (456, 417, 297, 147),   // 2 ciúme
        (766, 417, 295, 147),   // 3 lembrete
    };

    private readonly Plugin plugin;
    private bool settings, minimized;
    private float fs = 1f;

    public MainWindow(Plugin p) : base("SOFI###SOFIMain",
        ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse |
        ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse)
    {
        plugin = p;
        SizeCondition = ImGuiCond.Always;
    }

    public override void PreDraw()
    {
        var s = plugin.Config.WindowScale;
        Size = minimized ? new Vector2(MiniSize, MiniSize) : new Vector2(W, H) * s;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
    }

    public override void PostDraw() => ImGui.PopStyleVar(3);

    // ---------- helpers ----------
    private static uint Col(float r, float g, float b, float a = 1f) => ImGui.ColorConvertFloat4ToU32(new Vector4(r, g, b, a));
    private Vector2 o; private float s;
    private Vector2 P(float x, float y) => o + new Vector2(x, y) * s;

    private bool Hit(string id, float x, float y, float w, float h)
    {
        ImGui.SetCursorScreenPos(P(x, y));
        ImGui.InvisibleButton(id, new Vector2(w, h) * s);
        return ImGui.IsItemClicked();
    }

    private void Text(ImDrawListPtr dl, string t, Vector2 pos, uint col, bool shadow = false)
    {
        if (shadow) dl.AddText(pos + new Vector2(1, 1), Col(0, 0, 0, .55f), t);
        dl.AddText(pos, col, t);
    }

    private void CenterText(ImDrawListPtr dl, string t, Vector2 center, uint col, bool shadow = false)
    {
        var sz = ImGui.CalcTextSize(t);
        Text(dl, t, center - sz / 2, col, shadow);
    }

    // ---------- desenho ----------
    public override void Draw()
    {
        var cfg = plugin.Config; var sp = plugin.Spouse;
        s = cfg.WindowScale; fs = Math.Clamp(s * 1.35f, 0.7f, 1.6f);
        o = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        if (minimized) { DrawMini(dl, sp, cfg); return; }
        ImGui.SetWindowFontScale(fs);

        // fundo (modelo base ou moldura vazia p/ configurações)
        var bg = Res.Get(settings ? "ui_frame.png" : "ui_main.png").GetWrapOrEmpty();
        dl.AddImage(bg.Handle, o, o + new Vector2(W, H) * s);

        TitleBar(dl);
        if (settings) DrawSettings();
        else { DrawProfile(dl, cfg, sp); DrawButtons(dl, cfg, sp); }
        ImGui.SetWindowFontScale(1f);
    }

    /// <summary>Modo minimizado: só o ícone do SOFI (arraste para mover, clique para restaurar).</summary>
    private void DrawMini(ImDrawListPtr dl, SpouseService sp, Configuration cfg)
    {
        var min = o; var max = o + new Vector2(MiniSize, MiniSize);
        var icon = Res.Get("icon128.png").GetWrapOrEmpty();
        bool hov = ImGui.IsWindowHovered();
        dl.AddImageRounded(icon.Handle, min, max, Vector2.Zero, Vector2.One, Col(1, 1, 1), 16f, ImDrawFlags.RoundCornersAll);
        dl.AddRect(min, max, hov ? Col(1f, .85f, .55f) : Col(.55f, .23f, .26f), 16f, ImDrawFlags.RoundCornersAll, hov ? 3f : 2f);

        if (cfg.JealousyEnabled && sp.Watchers.Count > 0)
        {
            var bc = new Vector2(max.X - 9, min.Y + 9);
            dl.AddCircleFilled(bc, 11f, Col(.86f, .16f, .26f), 20);
            var t = sp.Watchers.Count.ToString();
            dl.AddText(bc - ImGui.CalcTextSize(t) / 2, Col(1, 1, 1), t);
        }
        if (hov) ImGui.SetTooltip(string.IsNullOrWhiteSpace(cfg.SpouseName) ? "SOFI" : cfg.SpouseName);
        if (hov && ImGui.IsMouseReleased(ImGuiMouseButton.Left) && ImGui.GetMouseDragDelta(ImGuiMouseButton.Left).Length() < 5f)
            minimized = false;
    }

    private void TitleBar(ImDrawListPtr dl)
    {
        // engrenagem (944,46) | minimizar (994,46) | fechar (1052,46)
        void Round(float cx, float cy) { if (ImGui.IsItemHovered()) dl.AddCircleFilled(P(cx, cy), 20 * s, Col(1, 1, 1, .18f)); }
        if (Hit("##gear", 924, 26, 40, 40)) settings = !settings;
        Round(944, 46);
        if (Hit("##min", 974, 26, 40, 40)) minimized = true;
        Round(994, 46);
        if (Hit("##close", 1032, 26, 40, 40)) IsOpen = false;
        Round(1052, 46);
    }

    private void DrawProfile(ImDrawListPtr dl, Configuration cfg, SpouseService sp)
    {
        // --- círculo da classe: preenche TODO o círculo, sem borda branca ---
        var c = P(524.3f, 164f); float r = 68f * s;
        dl.AddCircleFilled(c, r, Col(.24f, .13f, .16f), 48);
        if (sp.JobId > 0)
        {
            var icon = Plugin.Textures.GetFromGameIcon(new GameIconLookup(62100 + sp.JobId)).GetWrapOrEmpty();
            // UV recortado (0.07–0.93) remove a margem transparente do ícone => ele encosta na borda do círculo
            dl.AddImageRounded(icon.Handle, c - new Vector2(r, r), c + new Vector2(r, r),
                new Vector2(.07f, .07f), new Vector2(.93f, .93f), Col(1, 1, 1), r, ImDrawFlags.RoundCornersAll);
        }
        else CenterText(dl, "♥", c, Col(1, .75f, .8f), true);

        // selo de coração por cima (estava no desenho original)
        var badge = Res.Get("ui_badge.png").GetWrapOrEmpty();
        dl.AddImage(badge.Handle, P(571 - 27, 207 - 27), P(571 + 28, 207 + 28));

        // --- nome ---
        dl.PushClipRect(P(620, 124), P(853, 155), true);
        bool noName = string.IsNullOrWhiteSpace(cfg.SpouseName);
        var name = noName ? Loc.T("set_spouse") : cfg.SpouseName;
        CenterText(dl, name, P(736.5f, 139.5f), Col(1f, .96f, .88f), true);
        dl.PopClipRect();
        if (Hit("##name", 620, 124, 233, 31)) settings = true;

        // --- coração do perfil: clique cria o registro de casamento (imagem na Área de Trabalho) ---
        bool certClick = Hit("##cert", 901, 93, 156, 131);
        if (ImGui.IsItemHovered())
        {
            dl.AddRectFilled(P(901, 93), P(1057, 224), Col(1, 1, 1, .22f), 22 * s);
            ImGui.SetTooltip(Loc.T("tip_certificate"));
        }
        if (certClick) plugin.Certificate.Generate(() => settings = true);

        // --- local atual ---
        dl.PushClipRect(P(657, 176), P(837, 204), true);
        string loc = sp.Source switch
        {
            SpouseSource.Nearby or SpouseSource.Party or SpouseSource.OtherZone when sp.LocationName.Length > 0 => sp.LocationName,
            _ => Loc.T("status_unknown_short"),
        };
        CenterText(dl, loc, P(747, 190), Col(.42f, .22f, .20f));
        dl.PopClipRect();
        Hit("##loc", 657, 176, 180, 28);
        if (ImGui.IsItemHovered() && sp.Source is SpouseSource.Nearby or SpouseSource.Party) ImGui.SetTooltip($"{sp.Distance:F0}y");
    }

    private void DrawButtons(ImDrawListPtr dl, Configuration cfg, SpouseService sp)
    {
        string[] tips = { Loc.T("tip_locate"), Loc.T("tip_teleport"), Loc.T("tip_jealousy"), Loc.T("tip_reminder") };
        var rem = plugin.Reminder;

        // legenda pequena no rodapé de cada botão + estado (ligado/desligado)
        string[] cap =
        {
            cfg.Tracking ? Loc.T("tracking_on") : Loc.T("tracking_off"),
            "",
            !cfg.JealousyEnabled ? Loc.T("tracking_off") : sp.Watchers.Count > 0 ? Loc.T("cap_watching", sp.Watchers.Count) : Loc.T("active"),
            cfg.HasWeddingDate ? Loc.FormatDate(new DateTime(cfg.WeddingYear, cfg.WeddingMonth, cfg.WeddingDay)) : "",
        };
        bool[] on = { cfg.Tracking, false, cfg.JealousyEnabled, cfg.ReminderEnabled && cfg.HasWeddingDate };
        bool alarm = sp.Watchers.Count > 0 && cfg.JealousyEnabled;
        float pulse = .55f + .45f * MathF.Sin((float)ImGui.GetTime() * 5f);

        for (int i = 0; i < 4; i++)
        {
            var b = Btn[i];
            bool clicked = Hit($"##btn{i}", b.X, b.Y, b.W, b.H);
            bool hov = ImGui.IsItemHovered();
            var min = P(b.X, b.Y); var max = P(b.X + b.W, b.Y + b.H); float rd = 20 * s;

            if (hov) { dl.AddRectFilled(min, max, Col(1, 1, 1, .22f), rd); ImGui.SetTooltip(tips[i]); }
            if (on[i]) dl.AddRect(min, max, i == 2 && alarm ? Col(.95f, .2f, .3f, pulse) : Col(.95f, .72f, .25f, .95f), rd, ImDrawFlags.None, 3f * s);

            if (cap[i].Length > 0)
            {
                var col = i == 2 && alarm ? Col(.85f, .12f, .2f) : Col(.45f, .22f, .22f);
                ImGui.SetWindowFontScale(fs * .82f);
                CenterText(dl, cap[i], new Vector2((min.X + max.X) / 2, max.Y - 11 * s), col);
                ImGui.SetWindowFontScale(fs);
            }

            if (!clicked) continue;
            switch (i)
            {
                case 0:
                    cfg.Tracking = !cfg.Tracking; cfg.Save();
                    if (cfg.Tracking && sp.Source is not (SpouseSource.Nearby or SpouseSource.Party))
                        Plugin.Chat.Print("[SOFI] " + Loc.T(string.IsNullOrWhiteSpace(cfg.SpouseName) ? "no_spouse" : sp.Source == SpouseSource.OtherZone ? "status_other_zone" : "status_unknown"));
                    break;
                case 1: plugin.Teleport.TeleportToSpouse(); break;
                case 2: cfg.JealousyEnabled = !cfg.JealousyEnabled; cfg.Save(); break;
                case 3: break;   // por enquanto o calendário só exibe a data do casamento
            }
        }
    }

    private void DrawSettings()
    {
        var cfg = plugin.Config; var sp = plugin.Spouse;
        ImGui.SetCursorScreenPos(P(488, 108));
        // paleta pergaminho/rosé para combinar com a moldura
        ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(.30f, .14f, .14f, 1));
        ImGui.PushStyleColor(ImGuiCol.FrameBg, new Vector4(1f, .94f, .84f, .95f));
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, new Vector4(1f, .88f, .78f, 1));
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(.96f, .72f, .70f, 1));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(1f, .62f, .64f, 1));
        ImGui.PushStyleColor(ImGuiCol.CheckMark, new Vector4(.82f, .2f, .32f, 1));
        ImGui.PushStyleColor(ImGuiCol.SliderGrab, new Vector4(.82f, .2f, .32f, 1));
        ImGui.PushStyleColor(ImGuiCol.PopupBg, new Vector4(.99f, .93f, .84f, 1));
        ImGui.PushStyleColor(ImGuiCol.Header, new Vector4(.96f, .72f, .70f, .6f));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0, 0, 0, 0));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(4, 4));

        if (ImGui.BeginChild("##cfg", new Vector2(555, 405) * s, false))
        {
            ImGui.SetWindowFontScale(Math.Clamp(s * 1.25f, .75f, 1.4f));
            ImGui.TextColored(new Vector4(.7f, .2f, .3f, 1), "♥ " + Loc.T("settings"));
            ImGui.Spacing();

            ImGui.TextUnformatted(Loc.T("spouse_name") + ": ");
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(.7f, .2f, .3f, 1), string.IsNullOrWhiteSpace(cfg.SpouseName) ? Loc.T("spouse_none") : cfg.SpouseName);
            if (ImGui.Button(Loc.T("use_target"))) sp.MarkTarget();
            ImGui.Spacing();

            ImGui.TextUnformatted(Loc.T("wedding_date"));
            int wy = cfg.WeddingYear, wm = cfg.WeddingMonth, wd = cfg.WeddingDay;
            bool wch = false;
            ImGui.SetNextItemWidth(110 * s); wch |= ImGui.InputInt("##wy", ref wy, 0, 0);
            ImGui.SameLine(); ImGui.SetNextItemWidth(70 * s); wch |= ImGui.InputInt("##wm", ref wm, 0, 0);
            ImGui.SameLine(); ImGui.SetNextItemWidth(70 * s); wch |= ImGui.InputInt("##wd", ref wd, 0, 0);
            if (wch)
            {
                cfg.WeddingYear = Math.Clamp(wy, 0, 9999); cfg.WeddingMonth = Math.Clamp(wm, 0, 12); cfg.WeddingDay = Math.Clamp(wd, 0, 31);
                cfg.Save();
            }
            int days = cfg.ReminderDaysBefore; ImGui.SetNextItemWidth(120 * s);
            if (ImGui.InputInt(Loc.T("opt_reminder_days"), ref days)) { cfg.ReminderDaysBefore = Math.Clamp(days, 0, 60); cfg.Save(); }
            ImGui.Separator();

            bool a = cfg.ShowMapPin; if (ImGui.Checkbox(Loc.T("opt_map_pin"), ref a)) { cfg.ShowMapPin = a; cfg.Save(); }
            bool wp = cfg.ShowWorldPin; if (ImGui.Checkbox(Loc.T("opt_world_marker"), ref wp)) { cfg.ShowWorldPin = wp; cfg.Save(); }
            bool b = cfg.UseGameFlag; if (ImGui.Checkbox(Loc.T("opt_map_flag"), ref b)) { cfg.UseGameFlag = b; cfg.Save(); }
            bool c = cfg.JealousyAlert; if (ImGui.Checkbox(Loc.T("opt_jealousy_alert"), ref c)) { cfg.JealousyAlert = c; cfg.Save(); }
            bool he = cfg.ShowHudEyes; if (ImGui.Checkbox(Loc.T("opt_hud_eyes"), ref he)) { cfg.ShowHudEyes = he; cfg.Save(); }
            if (cfg.ShowHudEyes)
            {
                bool sl = cfg.EyesWhenSpouseLooks; if (ImGui.Checkbox(Loc.T("opt_eyes_spouse_looks"), ref sl)) { cfg.EyesWhenSpouseLooks = sl; cfg.Save(); }
                float ex = cfg.EyesOffsetX, ey = cfg.EyesOffsetY, es = cfg.EyesScale;
                ImGui.TextDisabled(Loc.T("opt_eyes_adjust"));
                ImGui.SetNextItemWidth(110 * s); bool c1 = ImGui.SliderFloat("##ex", ref ex, -120f, 120f, "%.0f");
                ImGui.SameLine(); ImGui.SetNextItemWidth(110 * s); bool c2 = ImGui.SliderFloat("##ey", ref ey, -120f, 120f, "%.0f");
                ImGui.SameLine(); ImGui.SetNextItemWidth(110 * s); bool c3 = ImGui.SliderFloat("##es", ref es, .5f, 2.5f, "%.2f");
                if (c1 || c2 || c3) { cfg.EyesOffsetX = ex; cfg.EyesOffsetY = ey; cfg.EyesScale = es; cfg.Save(); }
            }
            bool e = cfg.ReminderEnabled; if (ImGui.Checkbox(Loc.T("opt_reminder"), ref e)) { cfg.ReminderEnabled = e; cfg.Save(); }
            ImGui.Separator();

            ImGui.TextUnformatted(Loc.T("opt_window_scale")); ImGui.SameLine();
            if (ImGui.Button("-##wsm")) { cfg.WindowScale = MathF.Round(Math.Max(.5f, cfg.WindowScale - .1f), 2); cfg.Save(); }
            ImGui.SameLine(); ImGui.TextUnformatted($"{cfg.WindowScale:F2}"); ImGui.SameLine();
            if (ImGui.Button("+##wsp")) { cfg.WindowScale = MathF.Round(Math.Min(1.2f, cfg.WindowScale + .1f), 2); cfg.Save(); }

            ImGui.SetNextItemWidth(220 * s);
            int cur = Array.FindIndex(Loc.Languages, l => l.Code == cfg.Language);
            if (ImGui.BeginCombo(Loc.T("language"), Loc.Languages[Math.Max(cur, 0)].Name))
            {
                foreach (var (code, nm) in Loc.Languages)
                    if (ImGui.Selectable(nm, code == cfg.Language)) { cfg.Language = code; Loc.Current = code; cfg.Save(); }
                ImGui.EndCombo();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(10);
    }
}
