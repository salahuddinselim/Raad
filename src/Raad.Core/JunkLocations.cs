using System.Diagnostics;

namespace Raad.Core;

/// <summary>
/// A place apps leave files they can rebuild on their own: temp files, browser caches, crash reports, shader caches.
/// </summary>
/// <param name="Id">Stable identifier.</param>
/// <param name="Name">What the user sees ("Microsoft Edge cache").</param>
/// <param name="Description">One line on what is deleted and what happens afterwards.</param>
/// <param name="Roots">Folders whose contents are deleted. The folders themselves are kept.</param>
/// <param name="KeepRecent">Only delete files older than the temp-file age setting (files may still be in use).</param>
/// <param name="BlockedBy">A process name: while it runs, this location is not cleaned (e.g. a browser using its cache).</param>
/// <param name="BlockedByName">The friendly name of that program, for "Close Microsoft Edge first".</param>
public sealed record JunkLocation(
    string Id, string Name, string Description, IReadOnlyList<string> Roots,
    bool KeepRecent = false, string? BlockedBy = null, string? BlockedByName = null)
{
    public TimeSpan MinAge(TimeSpan setting) => KeepRecent ? setting : TimeSpan.Zero;

    public long Measure(TimeSpan setting, DateTime nowUtc) =>
        Roots.Sum(r => TempCleaner.Measure(r, MinAge(setting), nowUtc));

    public long Clean(TimeSpan setting, DateTime nowUtc) =>
        Roots.Sum(r => TempCleaner.Clean(r, MinAge(setting), nowUtc));
}

public static class JunkCatalog
{
    public const string TempId = "temp";

    private sealed record Chromium(string Id, string Name, string UserData, string Process);

    private static readonly Chromium[] Browsers =
    [
        new("edge", "Microsoft Edge", @"Microsoft\Edge\User Data", "msedge"),
        new("chrome", "Google Chrome", @"Google\Chrome\User Data", "chrome"),
        new("brave", "Brave", @"BraveSoftware\Brave-Browser\User Data", "brave"),
        new("vivaldi", "Vivaldi", @"Vivaldi\User Data", "vivaldi"),
    ];

    /// <summary>Per-profile cache folders in a Chromium browser. Cookies, history and passwords live elsewhere.</summary>
    private static readonly string[] ChromiumCaches = ["Cache", "Code Cache", "GPUCache"];

    /// <summary>Locations present on this PC, for the current user. Never needs administrator rights.</summary>
    public static IReadOnlyList<JunkLocation> Discover() =>
        Discover(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Path.GetTempPath());

    /// <summary>Locations under <paramref name="localAppData"/> that exist. Temp is always listed first.</summary>
    public static IReadOnlyList<JunkLocation> Discover(string localAppData, string tempPath)
    {
        var list = new List<JunkLocation>
        {
            new(TempId, "Temporary files", "Files apps left behind in your temp folder", [tempPath], KeepRecent: true),
        };

        foreach (var b in Browsers)
        {
            var roots = ChromiumProfiles(Path.Combine(localAppData, b.UserData))
                .SelectMany(p => ChromiumCaches.Select(c => Path.Combine(p, c)))
                .Where(Directory.Exists)
                .ToList();
            if (roots.Count > 0)
                list.Add(new(b.Id, $"{b.Name} cache", "Copies of web pages and images. Sign-ins, history and passwords are kept",
                    roots, BlockedBy: b.Process, BlockedByName: b.Name));
        }

        var firefox = Subfolders(Path.Combine(localAppData, @"Mozilla\Firefox\Profiles"))
            .Select(p => Path.Combine(p, "cache2"))
            .Where(Directory.Exists)
            .ToList();
        if (firefox.Count > 0)
            list.Add(new("firefox", "Firefox cache", "Copies of web pages and images. Sign-ins, history and passwords are kept",
                firefox, BlockedBy: "firefox", BlockedByName: "Firefox"));

        AddIfAny(list, new("crash", "Crash reports", "Reports and memory dumps saved after apps crashed",
            Existing(localAppData, "CrashDumps", @"Microsoft\Windows\WER\ReportArchive", @"Microsoft\Windows\WER\ReportQueue")));

        AddIfAny(list, new("shaders", "Graphics shader cache", "Rebuilt automatically. Games may load a little slower the first time",
            Existing(localAppData, "D3DSCache", @"NVIDIA\DXCache", @"NVIDIA\GLCache", @"AMD\DxCache", @"AMD\DxcCache", @"AMD\GLCache", @"Intel\ShaderCache"),
            KeepRecent: true));

        return list;
    }

    /// <summary>True while a process with this name (no ".exe") is running.</summary>
    public static bool IsRunning(string processName)
    {
        var processes = Process.GetProcessesByName(processName);
        foreach (var p in processes) p.Dispose();
        return processes.Length > 0;
    }

    private static void AddIfAny(List<JunkLocation> list, JunkLocation location)
    {
        if (location.Roots.Count > 0) list.Add(location);
    }

    private static List<string> Existing(string baseDir, params string[] relative) =>
        relative.Select(r => Path.Combine(baseDir, r)).Where(Directory.Exists).ToList();

    private static IEnumerable<string> ChromiumProfiles(string userData) =>
        Subfolders(userData).Where(p =>
        {
            var name = Path.GetFileName(p);
            return name == "Default" || name.StartsWith("Profile ", StringComparison.Ordinal) || name == "Guest Profile";
        });

    private static IEnumerable<string> Subfolders(string dir)
    {
        try
        {
            return Directory.Exists(dir)
                ? Directory.EnumerateDirectories(dir, "*", new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint }).ToList()
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
