using System.Collections.Generic;

namespace SOFI;

/// <summary>Textos do registro de casamento. O idioma do registro segue o idioma do mod.</summary>
internal sealed record CertText(string Title, string Sub, string[] Intro, string On, string[] Closing,
                                string Label1, string Label2, string DateFormat, string Culture);

internal static class CertificateTexts
{
    public static readonly Dictionary<string, CertText> ByLang = new()
    {
        ["pt-BR"] = new CertText(
            "REGISTRO DE CASAMENTO", "FINAL FANTASY XIV",
            new[] { "Em meio às estrelas de Eorzea, sob o mesmo céu que nos une,", "e diante de nossos amigos e entes queridos,", "declaramos, com amor e alegria, que nossas jornadas agora", "caminham lado a lado, para sempre." },
            "Celebrado em",
            new[] { "Que a Luz dos Cristais guie nossos passos,", "que a esperança nos mantenha unidos,", "e que o amor seja a força que nos leva adiante,", "em todas as nossas aventuras." },
            "Nome do(a) primeiro(a) noivo(a)", "Nome do(a) segundo(a) noivo(a)",
            "d 'de' MMMM 'de' yyyy", "pt-BR"),
        ["en"] = new CertText(
            "MARRIAGE CERTIFICATE", "FINAL FANTASY XIV",
            new[] { "Beneath the stars of Eorzea, under the same sky that binds us,", "and in the presence of our beloved friends and family,", "we joyfully declare that our journeys now walk side by side,", "with love, today and always." },
            "Celebrated on",
            new[] { "May the Light of the Crystals guide our steps,", "may hope keep us ever united,", "and may love be the strength that carries us forward,", "through every adventure yet to come." },
            "First partner’s name", "Second partner’s name",
            "MMMM d, yyyy", "en-US"),
        ["de"] = new CertText(
            "EHEURKUNDE", "FINAL FANTASY XIV",
            new[] { "Unter den Sternen Eorzeas, unter demselben Himmel, der uns verbindet,", "und im Beisein unserer Freunde und Liebsten,", "erklären wir voller Liebe und Freude, dass unsere Wege", "von nun an für immer gemeinsam weiterführen." },
            "Geschlossen am",
            new[] { "Möge das Licht der Kristalle unsere Schritte leiten,", "möge Hoffnung uns stets vereinen,", "und möge die Liebe die Kraft sein, die uns voranträgt,", "auf all unseren Abenteuern." },
            "Name der ersten Person", "Name der zweiten Person",
            "d. MMMM yyyy", "de-DE"),
        ["fr"] = new CertText(
            "CERTIFICAT DE MARIAGE", "FINAL FANTASY XIV",
            new[] { "Sous les étoiles d’Éorzéa, sous le même ciel qui nous unit,", "et devant nos amis et nos êtres chers,", "nous déclarons avec amour et joie que nos chemins", "avanceront désormais côte à côte, pour toujours." },
            "Célébré le",
            new[] { "Que la Lumière des Cristaux guide nos pas,", "que l’espoir nous garde unis,", "et que l’amour soit la force qui nous porte en avant,", "dans toutes nos aventures." },
            "Nom du/de la premier(ère) époux(se)", "Nom du/de la second(e) époux(se)",
            "d MMMM yyyy", "fr-FR"),
        ["ja"] = new CertText(
            "結婚証明書", "FINAL FANTASY XIV",
            new[] { "エオルゼアの星々の下、ふたりを結ぶ同じ空の下で、", "大切な友人や家族に見守られながら、", "愛と喜びを胸に、これからの旅路を", "いつまでも共に歩むことを誓います。" },
            "誓いの日",
            new[] { "クリスタルの光がふたりの歩みを導き、", "希望がいつもふたりを結び、", "愛が未来へ進む力となりますように。", "これからのすべての冒険とともに。" },
            "ひとり目のお名前", "ふたり目のお名前",
            "yyyy'年'M'月'd'日'", "ja-JP"),
    };
}
