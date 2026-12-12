namespace Raad.Core;

/// <summary>What fixes an issue: the Overview page turns these into buttons.</summary>
public enum HealthAction { FreeMemory, CleanUp, Startup }

public sealed record HealthIssue(string Title, string Detail, int Penalty, HealthAction Action);

public sealed record HealthReport(int Score, string Grade, IReadOnlyList<HealthIssue> Issues);

/// <param name="MemoryPercent">Recent average memory use (not a single spike).</param>
/// <param name="Drives">Every drive, with the one Windows is on named by <paramref name="SystemDrive"/>.</param>
/// <param name="SystemDrive">The Windows drive's letter, e.g. "C:".</param>
/// <param name="LowDiskGb">The low-space setting.</param>
/// <param name="StartupApps">Apps that start with Windows (switched on), not counting Raad.</param>
/// <param name="JunkBytes">Space Raad can free from temp files and caches; null while not measured yet.</param>
public sealed record HealthInputs(
    double MemoryPercent, IReadOnlyList<DriveStatus> Drives, string SystemDrive, double LowDiskGb,
    int StartupApps, long? JunkBytes);

/// <summary>
/// A 0–100 score for how much headroom the PC has, with the issues that cost points, worst first.
/// Every issue is something Raad can fix or show, so the score is never a dead end.
/// </summary>
public static class HealthScore
{
    public const int MemoryStart = 75, MemoryMaxPenalty = 30;
    public const int SystemDrivePenalty = 25, OtherDrivePenalty = 10, DriveMaxPenalty = 35;
    public const int StartupComfortable = 8, StartupMaxPenalty = 15;

    public static HealthReport Evaluate(HealthInputs i)
    {
        var issues = new List<HealthIssue>();

        if (i.MemoryPercent > MemoryStart)
        {
            var penalty = (int)Math.Round(Math.Min(MemoryMaxPenalty, (i.MemoryPercent - MemoryStart) / 20 * MemoryMaxPenalty));
            if (penalty > 0)
                issues.Add(new($"Memory is {i.MemoryPercent:0}% full", "Free memory from apps running in the background", penalty, HealthAction.FreeMemory));
        }

        var drivePenalty = 0;
        foreach (var d in i.Drives.Where(d => d.IsLow(i.LowDiskGb)).OrderByDescending(d => IsSystem(d, i.SystemDrive)))
        {
            var penalty = Math.Min(IsSystem(d, i.SystemDrive) ? SystemDrivePenalty : OtherDrivePenalty, DriveMaxPenalty - drivePenalty);
            if (penalty <= 0) break;
            drivePenalty += penalty;
            var why = IsSystem(d, i.SystemDrive) ? "Windows needs free space for updates and memory" : "Make room by cleaning or moving large files";
            issues.Add(new($"{d.Title} is almost full", $"{FormatSize(d.FreeBytes)} free. {why}", penalty, HealthAction.CleanUp));
        }

        if (i.StartupApps > StartupComfortable)
        {
            var penalty = Math.Min(StartupMaxPenalty, (i.StartupApps - StartupComfortable) * 2);
            issues.Add(new($"{i.StartupApps} apps start with Windows", "Each one makes signing in slower. Switch off the ones you don't need", penalty, HealthAction.Startup));
        }

        if (i.JunkBytes is { } junk && junk >= 1L << 30)
        {
            var penalty = junk >= 5L << 30 ? 10 : 5;
            issues.Add(new($"{FormatSize(junk)} of temporary files and caches", "Safe to delete. Apps rebuild what they need", penalty, HealthAction.CleanUp));
        }

        issues.Sort((a, b) => b.Penalty.CompareTo(a.Penalty));
        var score = Math.Clamp(100 - issues.Sum(x => x.Penalty), 0, 100);
        return new HealthReport(score, Grade(score), issues);
    }

    public static string Grade(int score) => score switch
    {
        >= 90 => "Excellent",
        >= 75 => "Good",
        >= 50 => "Fair",
        _ => "Needs attention",
    };

    private static bool IsSystem(DriveStatus d, string systemDrive) =>
        d.Letter.Equals(systemDrive.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    private static string FormatSize(long bytes) =>
        bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{bytes >> 20:N0} MB";
}
