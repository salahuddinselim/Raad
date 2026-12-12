using System.Globalization;

namespace Raad.Core;

public readonly record struct Sample(DateTime Time, double Value);

/// <summary>One value per minute for the last 24 hours (memory use), kept across restarts in a small text file.</summary>
public sealed class MetricHistory
{
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    private readonly List<Sample> _samples = [];

    public IReadOnlyList<Sample> Samples => _samples;

    public void Add(DateTime time, double value)
    {
        if (_samples.Count > 0 && time <= _samples[^1].Time) return; // clock went back: keep the line monotonic
        _samples.Add(new Sample(time, value));
        Trim(time);
    }

    /// <summary>The highest value in the window, or null when there are no samples.</summary>
    public Sample? Peak(DateTime now)
    {
        Trim(now);
        return _samples.Count == 0 ? null : _samples.MaxBy(s => s.Value);
    }

    private void Trim(DateTime now)
    {
        var cutoff = now - Window;
        var stale = _samples.FindIndex(s => s.Time >= cutoff);
        if (stale < 0) _samples.Clear();
        else if (stale > 0) _samples.RemoveRange(0, stale);
    }

    /// <summary>Reads the file; bad lines are skipped and a missing or unreadable file gives an empty history.</summary>
    public static MetricHistory Load(string path, DateTime now)
    {
        var history = new MetricHistory();
        try
        {
            if (!File.Exists(path)) return history;
            foreach (var line in File.ReadLines(path))
            {
                var parts = line.Split(',');
                if (parts.Length == 2
                    && DateTime.TryParse(parts[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time)
                    && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                    history.Add(time, value);
            }
            history.Trim(now);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return history;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllLines(temp, _samples.Select(s =>
            s.Time.ToString("o", CultureInfo.InvariantCulture) + "," + s.Value.ToString("0.#", CultureInfo.InvariantCulture)));
        File.Move(temp, path, overwrite: true);
    }
}
