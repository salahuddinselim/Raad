using System.Runtime.InteropServices;

namespace Raad.Core;

public readonly record struct MemoryStatus(ulong TotalBytes, ulong AvailableBytes)
{
    public double UsedPercent => TotalBytes == 0 ? 0 : 100.0 * (TotalBytes - AvailableBytes) / TotalBytes;
}

public static class SystemStats
{
    public static MemoryStatus Memory()
    {
        var status = new Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        return Native.GlobalMemoryStatusEx(ref status)
            ? new MemoryStatus(status.ullTotalPhys, status.ullAvailPhys)
            : default;
    }
}

/// <summary>Whole-machine CPU use since the previous call to <see cref="Sample"/>.</summary>
public sealed class CpuSampler
{
    private long _idle, _total;

    public double Sample()
    {
        if (!Native.GetSystemTimes(out var idle, out var kernel, out var user)) return 0;

        var total = kernel + user; // kernel time includes idle time
        var idleDelta = idle - _idle;
        var totalDelta = total - _total;
        _idle = idle;
        _total = total;

        return totalDelta <= 0 ? 0 : Math.Clamp(100.0 * (totalDelta - idleDelta) / totalDelta, 0, 100);
    }
}
