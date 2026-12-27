// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (c) 2026 PY2PE-Junior
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SVXPlayer;

internal static class SettingsStore
{
    private sealed class StoredSettings
    {
        public string Server { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 5300;
        public string Callsign { get; set; } = string.Empty;
        public string ProtectedAuthKey { get; set; } = string.Empty;
        public string DefaultTalkGroup { get; set; } = "0";
        public bool AutoConnect { get; set; } = true;
        public int PreKeyMs { get; set; } = 500;
        public int PostKeyMs { get; set; } = 250;
        public int AudioGainPercent { get; set; } = 100;
        public List<ScheduleItem> Schedules { get; set; } = new();
    }

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SVXPLAYER_BY_PY2PE-Junior");

    private static readonly string FilePath = Path.Combine(Folder, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static AppSettings? Load()
    {
        if (!File.Exists(FilePath)) return null;

        string json = File.ReadAllText(FilePath, Encoding.UTF8);
        StoredSettings? stored = JsonSerializer.Deserialize<StoredSettings>(json, JsonOptions);
        if (stored is null) return null;

        return new AppSettings
        {
            Server = stored.Server,
            Port = stored.Port,
            Callsign = stored.Callsign,
            AuthKey = Unprotect(stored.ProtectedAuthKey),
            DefaultTalkGroup = stored.DefaultTalkGroup,
            AutoConnect = stored.AutoConnect,
            PreKeyMs = stored.PreKeyMs,
            PostKeyMs = stored.PostKeyMs,
            AudioGainPercent = stored.AudioGainPercent,
            Schedules = stored.Schedules ?? new List<ScheduleItem>()
        };
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Folder);

        var stored = new StoredSettings
        {
            Server = settings.Server,
            Port = settings.Port,
            Callsign = settings.Callsign,
            ProtectedAuthKey = Protect(settings.AuthKey),
            DefaultTalkGroup = settings.DefaultTalkGroup,
            AutoConnect = settings.AutoConnect,
            PreKeyMs = settings.PreKeyMs,
            PostKeyMs = settings.PostKeyMs,
            AudioGainPercent = settings.AudioGainPercent,
            Schedules = settings.Schedules
        };

        string json = JsonSerializer.Serialize(stored, JsonOptions);
        string temp = FilePath + ".tmp";
        File.WriteAllText(temp, json, Encoding.UTF8);
        File.Move(temp, FilePath, true);
    }

    public static string SettingsPath => FilePath;

    private static string Protect(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        byte[] clear = Encoding.UTF8.GetBytes(value);
        byte[] encrypted = ProtectedData.Protect(clear, null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(encrypted);
    }

    private static string Unprotect(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        try
        {
            byte[] encrypted = Convert.FromBase64String(value);
            byte[] clear = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(clear);
        }
        catch
        {
            return string.Empty;
        }
    }
}
