using Raad.Core;

namespace Raad.Tests;

public sealed class JunkCatalogTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "RaadJunk_" + Guid.NewGuid().ToString("N"));
    private string Local => Path.Combine(_root, "Local");
    private string Temp => Path.Combine(_root, "Temp");

    public JunkCatalogTests()
    {
        Directory.CreateDirectory(Local);
        Directory.CreateDirectory(Temp);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Make(params string[] parts)
    {
        var path = Path.Combine([Local, .. parts]);
        Directory.CreateDirectory(path);
        return path;
    }

    private static void Write(string path, int bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
    }

    [Fact]
    public void Only_temp_is_listed_when_nothing_else_exists()
    {
        var list = JunkCatalog.Discover(Local, Temp);
        var only = Assert.Single(list);
        Assert.Equal(JunkCatalog.TempId, only.Id);
        Assert.True(only.KeepRecent);
    }

    [Fact]
    public void Finds_cache_folders_of_every_chromium_profile_but_never_profile_data()
    {
        var cache = Make(@"Microsoft\Edge\User Data\Default\Cache");
        var code = Make(@"Microsoft\Edge\User Data\Profile 2\Code Cache");
        Make(@"Microsoft\Edge\User Data\Default\Network");          // cookies live here: not a root
        Make(@"Microsoft\Edge\User Data\Crashpad\Cache");           // not a profile

        var edge = Assert.Single(JunkCatalog.Discover(Local, Temp), l => l.Id == "edge");
        Assert.Equal(new[] { cache, code }.Order(), edge.Roots.Order());
        Assert.Equal("msedge", edge.BlockedBy);
        Assert.False(edge.KeepRecent);
    }

    [Fact]
    public void Finds_firefox_crash_and_shader_caches()
    {
        Make(@"Mozilla\Firefox\Profiles\abc.default-release\cache2");
        Make("CrashDumps");
        Make(@"NVIDIA\DXCache");

        var ids = JunkCatalog.Discover(Local, Temp).Select(l => l.Id).ToList();
        Assert.Equal(["temp", "firefox", "crash", "shaders"], ids);
    }

    [Fact]
    public void Cleans_cache_contents_but_keeps_the_cache_folder()
    {
        var cache = Make(@"Google\Chrome\User Data\Default\Cache");
        Write(Path.Combine(cache, "Cache_Data", "f_000001"), 300);
        Write(Path.Combine(cache, "index"), 100);

        var chrome = Assert.Single(JunkCatalog.Discover(Local, Temp), l => l.Id == "chrome");
        var setting = TimeSpan.FromHours(24);
        Assert.Equal(400, chrome.Measure(setting, DateTime.UtcNow));
        Assert.Equal(400, chrome.Clean(setting, DateTime.UtcNow));
        Assert.True(Directory.Exists(cache));
        Assert.Empty(Directory.EnumerateFileSystemEntries(cache));
    }

    [Fact]
    public void Temp_keeps_recent_files()
    {
        Write(Path.Combine(Temp, "new.tmp"), 100);
        var temp = JunkCatalog.Discover(Local, Temp)[0];
        Assert.Equal(0, temp.Clean(TimeSpan.FromHours(24), DateTime.UtcNow));
        Assert.True(File.Exists(Path.Combine(Temp, "new.tmp")));
    }
}

public sealed class LargeFileFinderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "RaadLarge_" + Guid.NewGuid().ToString("N"));
    private readonly string _outside = Path.Combine(Path.GetTempPath(), "RaadLargeOut_" + Guid.NewGuid().ToString("N"));

    public LargeFileFinderTests()
    {
        Directory.CreateDirectory(_root);
        Directory.CreateDirectory(_outside);
    }

    public void Dispose()
    {
        var link = Path.Combine(_root, "link");
        if (Directory.Exists(link)) Directory.Delete(link);
        Directory.Delete(_root, recursive: true);
        Directory.Delete(_outside, recursive: true);
    }

    private string Write(string relative, int bytes, string? baseDir = null)
    {
        var path = Path.Combine(baseDir ?? _root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    [Fact]
    public void Returns_the_biggest_files_biggest_first_and_ignores_small_ones()
    {
        var a = Write("a.mkv", 5000);
        var b = Write(@"deep\down\b.iso", 9000);
        Write("c.zip", 3000);
        Write("tiny.txt", 10);

        var found = LargeFileFinder.Find(_root, minBytes: 1000, max: 2, [], CancellationToken.None);
        Assert.Equal([b, a], found.Select(f => f.Path));
        Assert.Equal(9000, found[0].Bytes);
    }

    [Fact]
    public void Skips_app_data_recycle_bin_and_given_system_folders()
    {
        Write(@"AppData\Local\big.bin", 5000);
        Write(@"$Recycle.Bin\S-1\big.bin", 5000);
        var system = Path.Combine(_root, "Windows");
        Write(@"Windows\big.bin", 5000);
        var keep = Write(@"Videos\film.mp4", 5000);

        var found = LargeFileFinder.Find(_root, 1000, 10, [system], CancellationToken.None);
        Assert.Equal([keep], found.Select(f => f.Path));
    }

    [Fact]
    public void Skips_dot_folders_and_hidden_folders()
    {
        Write(@".local\share\app\app.db", 5000);
        var hidden = Path.Combine(_root, "Hidden");
        Write(@"Hidden\data.bin", 5000);
        File.SetAttributes(hidden, File.GetAttributes(hidden) | FileAttributes.Hidden);
        var keep = Write(@"Downloads\video.webm", 5000);

        Assert.Equal([keep], LargeFileFinder.Find(_root, 1000, 10, [], CancellationToken.None).Select(f => f.Path));
    }

    [Fact]
    public void Never_follows_junctions()
    {
        Write("outside.bin", 5000, _outside);
        var link = Path.Combine(_root, "link");
        var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{_outside}\"")
        { CreateNoWindow = true, UseShellExecute = false };
        System.Diagnostics.Process.Start(psi)!.WaitForExit();
        Assert.True(Directory.Exists(link));

        Assert.Empty(LargeFileFinder.Find(_root, 1000, 10, [], CancellationToken.None));
    }

    [Fact]
    public void Can_be_cancelled()
    {
        Write(@"sub\a.bin", 5000);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => LargeFileFinder.Find(_root, 1000, 10, [], cts.Token));
    }

    [Fact]
    public void Missing_folder_returns_nothing() =>
        Assert.Empty(LargeFileFinder.Find(Path.Combine(_root, "nope"), 1, 10, [], CancellationToken.None));
}

public sealed class VersionDirectionTests
{
    [Theory]
    [InlineData("1.0", "2.1.0", true)]
    [InlineData("2.0.0", "2.1.0", true)]
    [InlineData("2.1.0", "2.0.0", false)]   // older build run after a newer one
    [InlineData("2.1", "2.1.0", false)]     // same version, written differently
    [InlineData("garbage", "2.1.0", true)]  // unreadable: never miss a real update
    public void Detects_upgrades_but_not_downgrades(string previous, string current, bool upgrade) =>
        Assert.Equal(upgrade, Settings.IsUpgrade(previous, current));
}

public sealed class HealthScoreTests
{
    private const long GB = 1L << 30;

    private static DriveStatus Drive(string root, long freeGb, long totalGb = 500) =>
        new(root, "", totalGb * GB, freeGb * GB, DriveType.Fixed);

    private static HealthInputs Healthy => new(50, [Drive(@"C:\", 200)], "C:", 20, 4, 100L << 20);

    [Fact]
    public void A_healthy_pc_scores_100_with_no_issues()
    {
        var report = HealthScore.Evaluate(Healthy);
        Assert.Equal(100, report.Score);
        Assert.Equal("Excellent", report.Grade);
        Assert.Empty(report.Issues);
    }

    [Theory]
    [InlineData(75, 0)]
    [InlineData(85, 15)]
    [InlineData(95, 30)]
    [InlineData(100, 30)]
    public void Memory_penalty_grows_above_75_percent_and_is_capped(double memory, int penalty)
    {
        var report = HealthScore.Evaluate(Healthy with { MemoryPercent = memory });
        Assert.Equal(100 - penalty, report.Score);
        if (penalty > 0) Assert.Equal(HealthAction.FreeMemory, report.Issues[0].Action);
    }

    [Fact]
    public void A_full_windows_drive_costs_more_than_a_full_data_drive()
    {
        var system = HealthScore.Evaluate(Healthy with { Drives = [Drive(@"C:\", 5)] });
        var data = HealthScore.Evaluate(Healthy with { Drives = [Drive(@"C:\", 200), Drive(@"D:\", 5)] });
        Assert.Equal(100 - HealthScore.SystemDrivePenalty, system.Score);
        Assert.Equal(100 - HealthScore.OtherDrivePenalty, data.Score);
        Assert.Equal(HealthAction.CleanUp, system.Issues[0].Action);
    }

    [Fact]
    public void Drive_penalties_are_capped()
    {
        var report = HealthScore.Evaluate(Healthy with
        {
            Drives = [Drive(@"C:\", 1), Drive(@"D:\", 1), Drive(@"E:\", 1), Drive(@"F:\", 1)],
        });
        Assert.Equal(100 - HealthScore.DriveMaxPenalty, report.Score);
        Assert.Equal(2, report.Issues.Count); // 25 + 10, then the cap is reached
    }

    [Theory]
    [InlineData(8, 100)]
    [InlineData(10, 96)]
    [InlineData(30, 85)]
    public void Startup_apps_beyond_eight_cost_points(int apps, int score) =>
        Assert.Equal(score, HealthScore.Evaluate(Healthy with { StartupApps = apps }).Score);

    [Theory]
    [InlineData(null, 100)]
    [InlineData(500L << 20, 100)]
    [InlineData(2L << 30, 95)]
    [InlineData(8L << 30, 90)]
    public void Junk_costs_points_from_one_gigabyte(long? junk, int score) =>
        Assert.Equal(score, HealthScore.Evaluate(Healthy with { JunkBytes = junk }).Score);

    [Fact]
    public void Issues_are_worst_first_and_score_never_goes_below_zero()
    {
        var report = HealthScore.Evaluate(new HealthInputs(100, [Drive(@"C:\", 1), Drive(@"D:\", 1)], "C:", 20, 40, 10L << 30));
        Assert.Equal(100 - 30 - 35 - 15 - 10, report.Score);
        Assert.Equal(report.Issues.OrderByDescending(i => i.Penalty).Select(i => i.Penalty), report.Issues.Select(i => i.Penalty));
        Assert.Equal("Needs attention", report.Grade);
    }

    [Theory]
    [InlineData(90, "Excellent")]
    [InlineData(89, "Good")]
    [InlineData(75, "Good")]
    [InlineData(74, "Fair")]
    [InlineData(50, "Fair")]
    [InlineData(49, "Needs attention")]
    public void Grades(int score, string grade) => Assert.Equal(grade, HealthScore.Grade(score));
}
