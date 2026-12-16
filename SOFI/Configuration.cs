using System;
using Dalamud.Configuration;

namespace SOFI;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public string Language { get; set; } = "pt-BR";   // pt-BR (padrão), en, ja, de, fr

    public string SpouseName { get; set; } = "";       // "Nome Sobrenome"

    // Data do casamento
    public int WeddingYear { get; set; } = 0;
    public int WeddingMonth { get; set; } = 0;
    public int WeddingDay { get; set; } = 0;

    public bool Tracking { get; set; } = false;          // botão "marcar no mapa e acompanhar"
    public float WindowScale { get; set; } = 0.75f;
    public uint LastJobId { get; set; } = 0;             // última classe vista do cônjuge

    public bool ShowMapPin { get; set; } = true;        // pin de coração NO MAPA DO JOGO (janela de mapa)
    public bool ShowWorldPin { get; set; } = false;     // opcional: pin sobre o cônjuge no mundo (desligado)
    public bool UseGameFlag { get; set; } = false;      // opcional: bandeira padrão do jogo (aparece no minimapa)
    public bool JealousyEnabled { get; set; } = true;
    public bool JealousyAlert { get; set; } = true;
    public bool ReminderEnabled { get; set; } = true;
    public int ReminderDaysBefore { get; set; } = 3;
    public string LastReminderDate { get; set; } = "";

    public float MapKRatio { get; set; } = 0f;              // escala do mapa aprendida pela calibração (acelera as próximas vezes)
    public bool EyesWhenSpouseLooks { get; set; } = true;  // olhinhos também abrem se o cônjuge olhar para outra pessoa
    public bool ShowHudEyes { get; set; } = true;       // olhinhos perto do minimapa (ciúme)
    public float EyesOffsetX { get; set; } = 0f;
    public float EyesOffsetY { get; set; } = 0f;
    public float EyesScale { get; set; } = 1f;

    /// <summary>Data em que o casal se casou (passado). Inválida se futura ou inexistente.</summary>
    public bool HasWeddingDate
    {
        get
        {
            if (WeddingYear < 2013 || WeddingYear > 9999 || WeddingMonth is < 1 or > 12 || WeddingDay < 1) return false;
            if (WeddingDay > DateTime.DaysInMonth(WeddingYear, WeddingMonth)) return false;
            return new DateTime(WeddingYear, WeddingMonth, WeddingDay) <= DateTime.Today;
        }
    }

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
