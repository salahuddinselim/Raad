using Raad.Core;

namespace Raad.Tests;

public sealed class SettingsAndLogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "RaadSettings_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Settings_round_trip()
    {
        var path = Path.Combine(_dir, "settings.json");
        new Settings { AlertRamPercent = 90, BlockedStartup = ["Docker Desktop"] }.Save(path);

        var loaded = Settings.Load(path)!;

        Assert.Equal(90, loaded.AlertRamPercent);
        Assert.Equal(["Docker Desktop"], loaded.BlockedStartup);
    }

    [Fact]
    public void Missing_or_corrupt_settings_count_as_first_run_and_corrupt_file_is_kept_aside()
    {
        var path = Path.Combine(_dir, "settings.json");
        Assert.Null(Settings.Load(path));

        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, "{ not json");
        Assert.Null(Settings.Load(path));
        Assert.False(File.Exists(path));
        Assert.Equal("{ not json", File.ReadAllText(path + ".bad"));
    }

    [Fact]
    public void Log_is_newest_first_and_survives_restart()
    {
        var path = Path.Combine(_dir, "activity.log");
        var log = new ActivityLog(path);
        log.Add("first");
        log.Add("second");

        Assert.EndsWith("second", log.Entries[0]);

        var reloaded = new ActivityLog(path);
        Assert.Equal(2, reloaded.Entries.Count);
        Assert.EndsWith("second", reloaded.Entries[0]);
    }
}
