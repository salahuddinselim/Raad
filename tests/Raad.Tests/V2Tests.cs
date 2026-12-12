using Raad.Core;
using Microsoft.Win32;

namespace Raad.Tests;

public sealed class MetricHistoryTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), "RaadHistory_" + Guid.NewGuid().ToString("N") + ".csv");
    private static readonly DateTime Now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Local);

    public void Dispose() => File.Delete(_file);

    [Fact]
    public void Keeps_only_the_last_24_hours()
    {
        var h = new MetricHistory();
        h.Add(Now.AddHours(-30), 50);
        h.Add(Now.AddHours(-23), 60);
        h.Add(Now, 70);
        Assert.Equal([60.0, 70.0], h.Samples.Select(s => s.Value));
    }

    [Fact]
    public void Ignores_samples_that_go_back_in_time()
    {
        var h = new MetricHistory();
        h.Add(Now, 70);
        h.Add(Now.AddMinutes(-1), 10);
        Assert.Single(h.Samples);
    }

    [Fact]
    public void Peak_is_the_highest_value()
    {
        var h = new MetricHistory();
        h.Add(Now.AddMinutes(-3), 40);
        h.Add(Now.AddMinutes(-2), 92);
        h.Add(Now.AddMinutes(-1), 55);
        Assert.Equal(92, h.Peak(Now)!.Value.Value);
        Assert.Null(new MetricHistory().Peak(Now));
    }

    [Fact]
    public void Survives_a_save_and_load_and_skips_bad_lines()
    {
        var h = new MetricHistory();
        h.Add(Now.AddMinutes(-2), 41.5);
        h.Add(Now.AddMinutes(-1), 42);
        h.Save(_file);
        File.AppendAllText(_file, "garbage\n,\n");

        var loaded = MetricHistory.Load(_file, Now);
        Assert.Equal([41.5, 42.0], loaded.Samples.Select(s => s.Value));
        Assert.Empty(MetricHistory.Load(_file + ".missing", Now).Samples);
    }
}

public sealed class DriveTests
{
    private const long Gb = 1L << 30;

    [Theory]
    [InlineData(466, 80, false)]   // big drive, plenty free
    [InlineData(466, 15, true)]    // big drive, under 20 GB
    [InlineData(117, 21, false)]
    [InlineData(1, 0.4, false)]    // 1 GB stick with 40% free is fine
    [InlineData(1, 0.05, true)]    // ...with 5% free it is not
    public void Low_space_scales_with_drive_size(double totalGb, double freeGb, bool low)
    {
        var d = new DriveStatus(@"E:\", "", (long)(totalGb * Gb), (long)(freeGb * Gb), DriveType.Fixed);
        Assert.Equal(low, d.IsLow(20));
    }

    [Fact]
    public void Title_uses_label_or_a_sensible_default()
    {
        Assert.Equal("Windows (C:)", new DriveStatus(@"C:\", "Windows", 1, 1, DriveType.Fixed).Title);
        Assert.Equal("USB drive (I:)", new DriveStatus(@"I:\", "", 1, 1, DriveType.Removable).Title);
    }

    [Fact]
    public void Each_drive_alerts_once_per_cooldown()
    {
        var policy = new LowSpacePolicy(TimeSpan.FromDays(1));
        var now = DateTime.Now;
        var c = new DriveStatus(@"C:\", "", 400 * Gb, 5 * Gb, DriveType.Fixed);
        var d = new DriveStatus(@"D:\", "", 400 * Gb, 5 * Gb, DriveType.Fixed);

        Assert.True(policy.ShouldAlert(c, 20, now));
        Assert.True(policy.ShouldAlert(d, 20, now));
        Assert.False(policy.ShouldAlert(c, 20, now.AddHours(1)));
        Assert.True(policy.ShouldAlert(c, 20, now.AddDays(1)));
    }
}

public sealed class InstalledProgramsTests : IDisposable
{
    private readonly string _scratch = @"Software\RaadTests_" + Guid.NewGuid().ToString("N") + @"\";

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_scratch.TrimEnd('\\'), throwOnMissingSubKey: false);

    private void Add(string key, params (string Name, object Value)[] values)
    {
        using var k = Registry.CurrentUser.CreateSubKey(_scratch + @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + key);
        foreach (var (name, value) in values) k.SetValue(name, value);
    }

    [Fact]
    public void Lists_real_programs_and_hides_components_and_updates()
    {
        Add("Zoom", ("DisplayName", "Zoom"), ("UninstallString", @"C:\zoom\uninstall.exe"), ("Publisher", "Zoom"), ("EstimatedSize", 2048));
        Add("7zip", ("DisplayName", "7-Zip"), ("UninstallString", @"C:\7z\uninst.exe"));
        Add("Hidden", ("DisplayName", "Runtime part"), ("UninstallString", "x.exe"), ("SystemComponent", 1));
        Add("KB1", ("DisplayName", "Update for X"), ("UninstallString", "x.exe"), ("ReleaseType", "Update"));
        Add("Child", ("DisplayName", "Plugin"), ("UninstallString", "x.exe"), ("ParentKeyName", "Zoom"));
        Add("NoUninstall", ("DisplayName", "Driver"));

        var list = new InstalledPrograms([(Registry.CurrentUser, false)], _scratch).List();

        Assert.Equal(["7-Zip", "Zoom"], list.Select(p => p.Name));
        Assert.Equal(2048 * 1024L, list[1].SizeBytes);
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\App\\unins000.exe\" /S", "C:\\Program Files\\App\\unins000.exe", "/S")]
    [InlineData("C:\\Program Files\\App\\uninstall.exe --remove", "C:\\Program Files\\App\\uninstall.exe", "--remove")]
    [InlineData("MsiExec.exe /I{1234-ABCD}", "MsiExec.exe", "/X{1234-ABCD}")]
    [InlineData("MsiExec.exe /X{1234-ABCD}", "MsiExec.exe", "/X{1234-ABCD}")]
    [InlineData("rundll32 foo.dll,Uninstall", "rundll32", "foo.dll,Uninstall")]
    public void Parses_uninstall_commands(string command, string file, string args)
    {
        Assert.Equal((file, args), InstalledPrograms.ParseCommand(command));
    }
}

public sealed class StoreAppTests : IDisposable
{
    private readonly string _scratch = @"Software\RaadTests_" + Guid.NewGuid().ToString("N") + @"\";

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_scratch.TrimEnd('\\'), throwOnMissingSubKey: false);

    [Theory]
    [InlineData("Microsoft.BingWeather", "Weather")]
    [InlineData("king.com.CandyCrushSaga", "King games (Candy Crush, ...)")]
    [InlineData("Microsoft.WindowsStore", null)]
    [InlineData("Microsoft.WindowsCalculator", null)]
    [InlineData("Microsoft.Windows.Photos", null)]
    public void Only_the_safe_list_counts_as_bloat(string package, string? expected)
    {
        Assert.Equal(expected, BloatCatalog.Match(package));
    }

    [Fact]
    public void Background_switch_round_trips()
    {
        var apps = new BackgroundApps(Registry.CurrentUser, _scratch);
        Assert.True(apps.IsAllowed("Contoso.App_abc"));

        apps.SetAllowed("Contoso.App_abc", false);
        Assert.False(apps.IsAllowed("Contoso.App_abc"));

        apps.SetAllowed("Contoso.App_abc", true);
        Assert.True(apps.IsAllowed("Contoso.App_abc"));
    }
}

public sealed class UpgradeTests
{
    [Fact]
    public void Settings_from_v1_report_an_update_once()
    {
        var settings = new Settings(); // a v1 file has no LastRunVersion
        Assert.Equal("1.0", settings.RecordRun("2.0.0"));
        Assert.Null(settings.RecordRun("2.0.0"));
        Assert.Equal("2.0.0", settings.LastRunVersion);
    }

    [Fact]
    public void V1_settings_file_loads_with_v2_defaults()
    {
        var file = Path.Combine(Path.GetTempPath(), "RaadSettings_" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(file, """{ "TrimRamPercent": 75, "BlockedStartup": ["OneDrive"] }""");
        try
        {
            var s = Settings.Load(file)!;
            Assert.Equal(75, s.TrimRamPercent);
            Assert.Equal(["OneDrive"], s.BlockedStartup);
            Assert.Equal("System", s.Theme);
            Assert.Null(s.LastRunVersion);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
