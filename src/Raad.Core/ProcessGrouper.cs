namespace Raad.Core;

public sealed record AppUsage(string Name, long Bytes, int Count);

public static class ProcessGrouper
{
    /// <summary>Windows parts that must never be offered for closing.</summary>
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        "csrss", "dwm", "winlogon", "fontdrvhost", "sihost", "ctfmon", "conhost", "svchost",
        "RuntimeBroker", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost",
        "TextInputHost", "SecurityHealthSystray", "taskhostw", "dllhost", "smartscreen",
        // Shared engines and drivers: ending them breaks every app that depends on them.
        "msedgewebview2", "NVDisplay.Container", "nvcontainer", "audiodg",
    };

    public static bool IsCloseable(string name, IEnumerable<string> neverClose) =>
        !Protected.Contains(name) && !neverClose.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>Groups processes by name (Chrome's many processes become one app) and returns the largest.</summary>
    public static IReadOnlyList<AppUsage> Top(
        IEnumerable<(string Name, long Bytes)> processes,
        IEnumerable<string> neverClose,
        int count)
    {
        var excluded = neverClose.ToList();

        return processes
            .Where(p => IsCloseable(p.Name, excluded))
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new AppUsage(g.First().Name, g.Sum(p => p.Bytes), g.Count()))
            .OrderByDescending(a => a.Bytes)
            .Take(count)
            .ToList();
    }
}
