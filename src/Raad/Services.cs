using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Raad.Core;

namespace Raad;

/// <summary>Shared state for the tray, monitor and dashboard. All members are used on the UI thread.</summary>
internal sealed class Services
{
    public static string Version { get; } = typeof(Services).Assembly.GetName().Version is { } v
        ? $"{v.Major}.{v.Minor}.{v.Build}" : "3.0.0";

    public required Settings Settings { get; init; }
    public required ActivityLog Log { get; init; }
    public required MetricHistory History { get; init; }
    public StartupManager Startup { get; } = new();
    public ProcessService Processes { get; } = new();
    public StoreApps StoreApps { get; } = new();
    public BackgroundApps Background { get; } = new();
    public InstalledPrograms Programs { get; } = new();

    /// <summary>The last 5 minutes of memory and CPU, sampled every 2 s even while the window is closed.</summary>
    public LiveStats Live { get; } = new();

    /// <summary>The last time Raad freed memory, for the Overview headline.</summary>
    public (long Bytes, DateTime At)? LastFreed { get; set; }

    /// <summary>Raised after settings were changed and saved from the Settings page.</summary>
    public event Action? SettingsChanged;

    /// <summary>The drive Windows is on (usually C:).</summary>
    public static DriveInfo SystemDrive { get; } = new(Path.GetPathRoot(Environment.SystemDirectory)!);

    public void SaveSettings()
    {
        try
        {
            Settings.Save(AppPaths.SettingsFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Add($"Could not save settings: {e.Message}");
        }
    }

    public void ApplySettings()
    {
        SaveSettings();
        SettingsChanged?.Invoke();
    }

    public void SaveHistory()
    {
        try
        {
            History.Save(AppPaths.HistoryFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Cleans on a worker thread, then records the time back on the UI thread. Returns bytes freed.</summary>
    public async Task<long> CleanTempAsync()
    {
        try
        {
            var minAge = TimeSpan.FromHours(Settings.TempMinAgeHours);
            var freed = await Task.Run(() => TempCleaner.Clean(Path.GetTempPath(), minAge, DateTime.UtcNow));
            Settings.LastTempCleanUtc = DateTime.UtcNow;
            SaveSettings();
            Log.Add($"Cleaned temp files: freed {Size(freed)}");
            _junkMeasuredAt = default; // re-measure next time
            return freed;
        }
        catch (Exception e)
        {
            Log.Add($"Temp clean failed: {e.Message}");
            return 0;
        }
    }

    /// <summary>Bytes that can be cleaned right now (open browsers' caches excluded); null until measured.</summary>
    public long? JunkBytes { get; private set; }

    private DateTime _junkMeasuredAt;

    /// <summary>Finds and measures every junk location on a worker thread.</summary>
    public async Task<IReadOnlyList<(JunkLocation Location, long Bytes)>> MeasureJunkAsync()
    {
        var setting = TimeSpan.FromHours(Settings.TempMinAgeHours);
        var (result, cleanable) = await Task.Run(() =>
        {
            var found = JunkCatalog.Discover().Select(l => (l, Measure(l, setting))).ToList();
            // Only what can be cleaned right now: an open browser's cache can't be, so counting it
            // would leave the health score stuck after the user cleans everything they can.
            var now = found.Where(f => f.l.BlockedBy is not { } p || !JunkCatalog.IsRunning(p)).Sum(f => f.Item2);
            return (found, now);
        });
        JunkBytes = cleanable;
        _junkMeasuredAt = DateTime.Now;
        return result;

        static long Measure(JunkLocation l, TimeSpan setting)
        {
            try { return l.Measure(setting, DateTime.UtcNow); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
        }
    }

    /// <summary>Re-measures junk when the last measurement is older than <paramref name="maxAge"/>.</summary>
    public async Task<long?> JunkBytesAsync(TimeSpan maxAge)
    {
        if (JunkBytes is null || DateTime.Now - _junkMeasuredAt > maxAge) await MeasureJunkAsync();
        return JunkBytes;
    }

    /// <summary>Cleans one location unless its program is running. Never throws; logs what happened.</summary>
    public async Task<long> CleanJunkAsync(JunkLocation location)
    {
        if (location.Id == JunkCatalog.TempId) return await CleanTempAsync();
        if (location.BlockedBy is { } process && JunkCatalog.IsRunning(process))
        {
            Log.Add($"Skipped {location.Name}: {location.BlockedByName} is open");
            return 0;
        }
        try
        {
            var setting = TimeSpan.FromHours(Settings.TempMinAgeHours);
            var freed = await Task.Run(() => location.Clean(setting, DateTime.UtcNow));
            Log.Add($"Cleaned {location.Name}: freed {Size(freed)}");
            _junkMeasuredAt = default;
            return freed;
        }
        catch (Exception e)
        {
            Log.Add($"Could not clean {location.Name}: {e.Message}");
            return 0;
        }
    }

    /// <summary>Trims the memory of background apps now. Returns bytes freed.</summary>
    public async Task<long> FreeMemoryAsync()
    {
        try
        {
            var before = SystemStats.Memory();
            var count = await Task.Run(Processes.TrimBackground);
            var freed = Math.Max(0, (long)SystemStats.Memory().AvailableBytes - (long)before.AvailableBytes);
            LastFreed = (freed, DateTime.Now);
            Log.Add($"Freed {Size(freed)} of memory from {count} background apps (you asked)");
            return freed;
        }
        catch (Exception e)
        {
            Log.Add($"Could not free memory: {e.Message}");
            return 0;
        }
    }

    /// <summary>Asks the app to close; if it has no window, ends it only when <paramref name="confirmEnd"/> agrees.</summary>
    public void CloseApp(string name, Func<bool> confirmEnd)
    {
        try
        {
            if (!ProcessGrouper.IsCloseable(name, Settings.NeverClose))
                Log.Add($"{name} is protected and was not closed");
            else if (Processes.CloseWindows(name))
                Log.Add($"Asked {name} to close");
            else if (confirmEnd())
                Log.Add(Processes.End(name));
        }
        catch (Exception e)
        {
            Log.Add($"Could not close {name}: {e.Message}");
        }
    }

    public static string Size(long bytes) =>
        bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{bytes >> 20:N0} MB";

    public static string Ago(DateTime time)
    {
        var span = DateTime.Now - time;
        return span.TotalMinutes switch
        {
            < 1 => "just now",
            < 2 => "a minute ago",
            < 60 => $"{(int)span.TotalMinutes} minutes ago",
            < 120 => "an hour ago",
            < 1440 => $"{(int)span.TotalHours} hours ago",
            _ => "over a day ago",
        };
    }
}

/// <summary>
/// Rolling memory and CPU samples for the Overview charts. Both reads are a single cheap Windows call,
/// so sampling continuously costs nothing noticeable and the charts are already full when the window opens.
/// </summary>
internal sealed class LiveStats
{
    public const int Slots = 150; // 5 minutes at one sample every 2 s

    private readonly System.Collections.Generic.Queue<double> _memory = new();
    private readonly System.Collections.Generic.Queue<double> _cpu = new();
    private readonly CpuSampler _sampler = new();

    public MemoryStatus Memory { get; private set; }
    public double Cpu { get; private set; }

    public double[] MemoryValues => _memory.ToArray();
    public double[] CpuValues => _cpu.ToArray();

    public void Sample()
    {
        Memory = SystemStats.Memory();
        Cpu = _sampler.Sample();
        Push(_memory, Memory.UsedPercent);
        Push(_cpu, Cpu);
    }

    private static void Push(System.Collections.Generic.Queue<double> queue, double value)
    {
        queue.Enqueue(value);
        while (queue.Count > Slots) queue.Dequeue();
    }
}
