namespace Raad.Core;

public sealed record DriveStatus(string Root, string Label, long TotalBytes, long FreeBytes, DriveType Type)
{
    public string Letter => Root.TrimEnd('\\');

    public string Title => $"{(string.IsNullOrWhiteSpace(Label) ? DefaultLabel : Label)} ({Letter})";

    private string DefaultLabel => Type == DriveType.Removable ? "USB drive" : "Local disk";

    public double UsedPercent => TotalBytes <= 0 ? 0 : 100.0 * (TotalBytes - FreeBytes) / TotalBytes;

    public double FreeGb => FreeBytes / (double)(1L << 30);

    /// <summary>
    /// Nearly full: less than <paramref name="thresholdGb"/> free, but on drives smaller than ten times that,
    /// less than 10% free (a 1 GB USB stick is never going to have 20 GB free).
    /// </summary>
    public bool IsLow(double thresholdGb)
    {
        var limit = Math.Min(thresholdGb * (1L << 30), TotalBytes * 0.10);
        return FreeBytes < limit;
    }
}

public static class Drives
{
    /// <summary>Fixed and removable drives that are ready. Network, optical and empty card readers are skipped.</summary>
    public static IReadOnlyList<DriveStatus> List()
    {
        var list = new List<DriveStatus>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType is not (DriveType.Fixed or DriveType.Removable) || !d.IsReady || d.TotalSize <= 0) continue;
                list.Add(new DriveStatus(d.Name, d.VolumeLabel, d.TotalSize, d.AvailableFreeSpace, d.DriveType));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return list;
    }
}

/// <summary>Warns about each nearly full drive at most once per cooldown.</summary>
public sealed class LowSpacePolicy(TimeSpan cooldown)
{
    private readonly Dictionary<string, DateTime> _lastAlert = new(StringComparer.OrdinalIgnoreCase);

    public bool ShouldAlert(DriveStatus drive, double thresholdGb, DateTime now)
    {
        if (!drive.IsLow(thresholdGb)) return false;
        if (_lastAlert.TryGetValue(drive.Letter, out var last) && now - last < cooldown) return false;
        _lastAlert[drive.Letter] = now;
        return true;
    }
}
