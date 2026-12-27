// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (c) 2026 PY2PE-Junior
namespace SVXPlayer;

public enum ScheduleRecurrence
{
    Once,
    Daily
}

public sealed class ScheduleItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public bool Enabled { get; set; } = true;
    public DateTime ScheduledAt { get; set; } = DateTime.Now.AddMinutes(5);
    public ScheduleRecurrence Recurrence { get; set; } = ScheduleRecurrence.Once;
    public uint TalkGroup { get; set; }
    public string FilePath { get; set; } = string.Empty;
    public string LastRunDate { get; set; } = string.Empty;

    public string DateText => Recurrence == ScheduleRecurrence.Daily ? "Todos os dias" : ScheduledAt.ToString("dd/MM/yyyy");
    public string TimeText => ScheduledAt.ToString("HH:mm:ss");
    public string RecurrenceText => Recurrence == ScheduleRecurrence.Daily ? "Diário" : "Uma vez";
    public string FileName => Path.GetFileName(FilePath);
}

internal sealed class AppSettings
{
    public string Server { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 5300;
    public string Callsign { get; set; } = string.Empty;
    public string AuthKey { get; set; } = string.Empty;
    public string DefaultTalkGroup { get; set; } = "0";
    public bool AutoConnect { get; set; } = true;
    public int PreKeyMs { get; set; } = 500;
    public int PostKeyMs { get; set; } = 250;
    public int AudioGainPercent { get; set; } = 100;
    public List<ScheduleItem> Schedules { get; set; } = new();
}

internal static class ScheduleRules
{
    public static bool IsDue(ScheduleItem item, DateTime now)
    {
        if (!item.Enabled) return false;
        if (item.Recurrence == ScheduleRecurrence.Once)
            return now >= item.ScheduledAt && now - item.ScheduledAt <= TimeSpan.FromSeconds(90);
        if (item.LastRunDate == now.ToString("yyyy-MM-dd") || now.Date < item.ScheduledAt.Date)
            return false;
        var target = now.Date + item.ScheduledAt.TimeOfDay;
        return now >= target && now - target <= TimeSpan.FromSeconds(90);
    }
}
