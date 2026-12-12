using System.Text.Json;

namespace Raad.Core;

public sealed class Settings
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public int TrimRamPercent { get; set; } = 80;
    public int AlertRamPercent { get; set; } = 85;
    public int AlertSustainSeconds { get; set; } = 120;
    public int AlertCooldownMinutes { get; set; } = 30;
    public int LowDiskGb { get; set; } = 20;
    public int TempMinAgeHours { get; set; } = 24;
    public bool StartWithWindows { get; set; } = true;

    /// <summary>Startup entries the user turned off; Raad keeps them off.</summary>
    public List<string> BlockedStartup { get; set; } = [];

    /// <summary>Process names never suggested for closing.</summary>
    public List<string> NeverClose { get; set; } = ["explorer", "Raad", "claude", "Code", "devenv"];

    public DateTime LastTempCleanUtc { get; set; }

    /// <summary>"System", "Light" or "Dark".</summary>
    public string Theme { get; set; } = "System";

    /// <summary>The Raad version that last ran with these settings. Missing in files written by Raad 1.x.</summary>
    public string? LastRunVersion { get; set; }

    /// <summary>
    /// Records that <paramref name="version"/> is running. Returns the version it was updated from,
    /// or null when nothing changed. Settings from Raad 1.x count as an update from "1.0".
    /// </summary>
    public string? RecordRun(string version)
    {
        var previous = LastRunVersion ?? "1.0";
        LastRunVersion = version;
        return previous == version ? null : previous;
    }

    /// <summary>
    /// True when <paramref name="current"/> is newer than <paramref name="previous"/> ("2.0.0" → "2.1.0").
    /// A version that can't be read counts as an upgrade, so a real update is never missed.
    /// </summary>
    public static bool IsUpgrade(string previous, string current) =>
        !Version.TryParse(previous, out var from) || !Version.TryParse(current, out var to) || Normalize(to) > Normalize(from);

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    /// <summary>
    /// Returns null on first run. An unreadable file is renamed to .bad and also returns null,
    /// so the caller sets up afresh instead of silently running on empty settings.
    /// </summary>
    public static Settings? Load(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json)
                ?? throw new JsonException("settings file is empty");
        }
        catch (JsonException)
        {
            File.Move(path, path + ".bad", overwrite: true);
            return null;
        }
    }

    /// <summary>Writes a temp file then swaps it in, so a crash mid-save never leaves a broken file.</summary>
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, path, overwrite: true);
    }
}
