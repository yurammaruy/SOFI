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

    public bool ShowWorldMarker { get; set; } = true;   // asa flutuando sobre o cônjuge
    public bool SetMapFlag { get; set; } = true;        // marcador no mapa do jogo
    public bool JealousyEnabled { get; set; } = true;
    public bool JealousyAlert { get; set; } = true;
    public bool ReminderEnabled { get; set; } = true;
    public int ReminderDaysBefore { get; set; } = 3;
    public string LastReminderDate { get; set; } = "";

    public bool HasWeddingDate => WeddingYear > 0 && WeddingMonth is >= 1 and <= 12 && WeddingDay is >= 1 and <= 31;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
