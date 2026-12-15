using System;

namespace SOFI;

/// <summary>Lembrete do aniversário de casamento (data informada pelo jogador — o jogo não a expõe).</summary>
public sealed class ReminderService
{
    private readonly Configuration config;
    private DateTime next = DateTime.MinValue;
    public ReminderService(Configuration c) => config = c;

    public static DateTime? NextAnniversary(Configuration c, DateTime today)
    {
        if (!c.HasWeddingDate) return null;
        int day = Math.Min(c.WeddingDay, DateTime.DaysInMonth(today.Year, c.WeddingMonth));
        var a = new DateTime(today.Year, c.WeddingMonth, day);
        if (a < today.Date)
        {
            day = Math.Min(c.WeddingDay, DateTime.DaysInMonth(today.Year + 1, c.WeddingMonth));
            a = new DateTime(today.Year + 1, c.WeddingMonth, day);
        }
        return a;
    }

    public int? DaysTogether()
    {
        if (!config.HasWeddingDate) return null;
        try { return (int)(DateTime.Today - new DateTime(config.WeddingYear, config.WeddingMonth, config.WeddingDay)).TotalDays; }
        catch { return null; }
    }

    public void Update()
    {
        if (DateTime.UtcNow < next) return;
        next = DateTime.UtcNow.AddMinutes(1);
        if (!config.ReminderEnabled || !config.HasWeddingDate || Plugin.Objects.LocalPlayer == null) return;

        var today = DateTime.Today;
        var key = today.ToString("yyyy-MM-dd");
        if (config.LastReminderDate == key) return;           // 1 aviso por dia

        var ann = NextAnniversary(config, today)!.Value;
        int left = (ann - today).Days;
        if (left == 0)
        {
            var msg = Loc.T("anniversary_today", today.Year - config.WeddingYear);
            Plugin.Toast.ShowQuest(msg); Plugin.Chat.Print("[SOFI] " + msg);
        }
        else if (left <= config.ReminderDaysBefore)
            Plugin.Chat.Print("[SOFI] " + Loc.T("days_until", left));
        else return;

        config.LastReminderDate = key; config.Save();
    }
}
