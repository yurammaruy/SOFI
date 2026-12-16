using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace SOFI;

/// <summary>
/// Registro de casamento simbólico: desenha data e as duas assinaturas sobre o modelo e salva um PNG na Área de Trabalho.
/// Coordenadas abaixo estão no espaço do modelo (1055 x 1491); o resultado sai em 2x (2110 x 2982).
/// </summary>
public sealed class CertificateService
{
    private const int S = 2;
    private readonly Configuration config;
    private bool busy;

    public CertificateService(Configuration c) => config = c;

    /// <summary>Clique no coração do menu. Roda em segundo plano para não travar o jogo.</summary>
    public void Generate(Action? openSettings = null)
    {
        if (busy) return;
        var me = Plugin.Objects.LocalPlayer;
        if (me == null || string.IsNullOrWhiteSpace(config.SpouseName))
        { Plugin.Chat.PrintError("[SOFI] " + Loc.T("no_spouse")); openSettings?.Invoke(); return; }
        if (!config.HasWeddingDate)
        { Plugin.Chat.PrintError("[SOFI] " + Loc.T("no_date")); openSettings?.Invoke(); return; }

        string lang = Loc.Current, n1 = me.Name.TextValue, n2 = config.SpouseName, fileTitle = Loc.T("cert_filename");
        var date = new DateTime(config.WeddingYear, config.WeddingMonth, config.WeddingDay);

        busy = true;
        Plugin.Chat.Print("[SOFI] " + Loc.T("cert_generating"));
        Task.Run(() =>
        {
            try
            {
                var path = Render(lang, n1, n2, date, fileTitle);
                Plugin.Framework.RunOnFrameworkThread(() => Plugin.Chat.Print("[SOFI] " + Loc.T("cert_saved", path)));
            }
            catch (Exception e)
            {
                Plugin.Log.Error(e, "SOFI: falha ao criar o registro de casamento");
                Plugin.Framework.RunOnFrameworkThread(() => Plugin.Chat.PrintError("[SOFI] " + Loc.T("cert_error", e.Message)));
            }
            finally { busy = false; }
        });
    }

    // cores
    private static readonly Color InkA = Color.FromRgb(22, 30, 96), InkB = Color.FromRgb(92, 30, 38);
    private static readonly Color Txt = Color.FromRgb(58, 36, 20), Brown = Color.FromRgb(125, 75, 25), Rule = Color.FromRgb(150, 104, 48);

    private static string Render(string lang, string name1, string name2, DateTime date, string fileTitle)
    {
        var t = CertificateTexts.ByLang.TryGetValue(lang, out var tx) ? tx : CertificateTexts.ByLang["en"];
        string dir = Path.Combine(Plugin.PluginInterface.AssemblyLocation.DirectoryName!, "Resources", "certificate");
        string fonts = Path.Combine(dir, "fonts");

        var fc = new FontCollection();
        var latin = fc.Add(Path.Combine(fonts, "NotoSerif-Latin.ttf"));
        var body = lang == "ja" ? fc.Add(Path.Combine(fonts, "NotoSerifJP-Subset.ttf")) : latin;
        var sigA = fc.Add(Path.Combine(fonts, "Z003-Script-Latin.ttf"));          // assinatura 1 (caligráfica)
        var sigB = fc.Add(Path.Combine(fonts, "FreeSerif-Italic-Latin.ttf"));     // assinatura 2 (itálico solto)

        CultureInfo ci;
        try { ci = CultureInfo.GetCultureInfo(t.Culture); } catch { ci = CultureInfo.InvariantCulture; }
        string dateText = date.ToString(t.DateFormat, ci);

        using var img = Image.Load<Rgba32>(Path.Combine(dir, "template.png"));
        int w = img.Width * S, h = img.Height * S;
        img.Mutate(c => c.Resize(w, h, KnownResamplers.Lanczos3));

        const float cx = 527f, lineH = 31f;
        img.Mutate(c =>
        {
            Center(c, t.Title, Fit(body, t.Title, 36, 620), cx, 506, Brown);
            Center(c, t.Sub, latin.CreateFont(13 * S, FontStyle.Regular), cx, 534, Brown);
            HLine(c, 183, 872, 549, 1.6f, Rule);

            for (int i = 0; i < t.Intro.Length; i++) Center(c, t.Intro[i], Fit(body, t.Intro[i], 19.5f, 640), cx, 592 + i * lineH, Txt);
            HLine(c, 405, 652, 718, 1.2f, Rule);

            Center(c, t.On, Fit(body, t.On, 18, 300), cx, 806, Txt);
            Center(c, dateText, Fit(body, dateText, 26, 380), cx, 851, Color.FromRgb(80, 46, 20));
            HLine(c, 332, 723, 872, 1.4f, Rule);

            for (int i = 0; i < t.Closing.Length; i++) Center(c, t.Closing[i], Fit(body, t.Closing[i], 19.5f, 640), cx, 948 + i * lineH, Txt);

            // linhas de assinatura, coração e rótulos
            HLine(c, 240, 495, 1250, 1.4f, Rule);
            HLine(c, 560, 815, 1250, 1.4f, Rule);
            FillHeart(c, cx, 1236, 15, Color.FromRgb(206, 74, 96));
            Center(c, t.Label1, Fit(body, t.Label1, 13.5f, 265), 367.5f, 1268, Color.FromRgb(98, 62, 32));
            Center(c, t.Label2, Fit(body, t.Label2, 13.5f, 265), 687.5f, 1268, Color.FromRgb(98, 62, 32));
        });

        // duas assinaturas, cada uma com fonte, cor e leve inclinação próprias
        Signature(img, name1, sigA, 64, InkA, 367.5f, 1222, 245, -2.5f);
        Signature(img, name2, sigB, 50, InkB, 687.5f, 1224, 245, 1.5f);

        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrEmpty(desktop))
            desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Desktop");
        Directory.CreateDirectory(desktop);

        string safe(string s) { foreach (var ch in Path.GetInvalidFileNameChars()) s = s.Replace(ch, '_'); return s; }
        string path = Path.Combine(desktop, safe($"SOFI - {fileTitle} - {name1} & {name2}") + ".png");
        img.SaveAsPng(path);
        return path;
    }

    // ---------- helpers de desenho (x, y no espaço do modelo; S aplicado aqui) ----------
    private static Font Fit(FontFamily fam, string text, float size, float maxW)
    {
        var f = fam.CreateFont(size * S, FontStyle.Regular);
        float width = TextMeasurer.MeasureSize(text, new TextOptions(f)).Width;
        return width > maxW * S ? fam.CreateFont(size * S * (maxW * S / width), FontStyle.Regular) : f;
    }

    private static void Center(IImageProcessingContext c, string text, Font font, float x, float y, Color color)
    {
        var o = new RichTextOptions(font)
        {
            Origin = new PointF(x * S, y * S),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        c.DrawText(o, text, color);
    }

    private static void HLine(IImageProcessingContext c, float x0, float x1, float y, float width, Color color) =>
        c.DrawLine(color, width * S, new PointF(x0 * S, y * S), new PointF(x1 * S, y * S));

    private static void FillHeart(IImageProcessingContext c, float cx, float cy, float size, Color color)
    {
        var pts = new PointF[90];
        for (int i = 0; i < pts.Length; i++)
        {
            double a = i * 2 * Math.PI / pts.Length;
            double hx = 16 * Math.Pow(Math.Sin(a), 3);
            double hy = -(13 * Math.Cos(a) - 5 * Math.Cos(2 * a) - 2 * Math.Cos(3 * a) - Math.Cos(4 * a));
            pts[i] = new PointF((float)(cx + hx * size / 16) * S, (float)(cy + hy * size / 16) * S);
        }
        c.FillPolygon(color, pts);
    }

    private static void Signature(Image<Rgba32> img, string text, FontFamily fam, float size, Color color,
                                  float cx, float cy, float maxW, float angle)
    {
        var f = Fit(fam, text, size, maxW);
        float tw = TextMeasurer.MeasureSize(text, new TextOptions(f)).Width;
        int lw = (int)tw + 80 * S, lh = (int)(size * 2.2f * S);
        using var layer = new Image<Rgba32>(lw, lh);                 // camada transparente
        layer.Mutate(c => Center(c, text, f, lw / 2f / S, lh / 2f / S, color));
        layer.Mutate(c => c.Rotate(angle));
        var at = new Point((int)(cx * S - layer.Width / 2f), (int)(cy * S - layer.Height / 2f));
        img.Mutate(c => c.DrawImage(layer, at, 1f));
    }
}
