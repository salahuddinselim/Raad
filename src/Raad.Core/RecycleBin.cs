using System.Runtime.InteropServices;

namespace Raad.Core;

public readonly record struct RecycleBinInfo(long Bytes, long Items);

/// <summary>The Recycle Bin on every drive, for the current user.</summary>
public static class RecycleBin
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    private const uint SHERB_NOCONFIRMATION = 0x1, SHERB_NOPROGRESSUI = 0x2, SHERB_NOSOUND = 0x4;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? rootPath, ref SHQUERYRBINFO info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? rootPath, uint flags);

    public static RecycleBinInfo Query()
    {
        var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        return SHQueryRecycleBin(null, ref info) == 0 ? new RecycleBinInfo(info.i64Size, info.i64NumItems) : default;
    }

    /// <summary>
    /// Puts the most recently deleted file that came from <paramref name="originalPath"/> back where it was.
    /// Returns false when it is no longer in the Recycle Bin. Call on an STA (UI) thread: it uses the Windows shell.
    /// </summary>
    public static bool Restore(string originalPath)
    {
        var shellType = Type.GetTypeFromProgID("Shell.Application") ?? throw new InvalidOperationException("Windows shell not available");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic? match = null;
        DateTime newest = DateTime.MinValue;
        foreach (dynamic item in shell.Namespace(10).Items()) // 10 = the Recycle Bin
        {
            string from = item.ExtendedProperty("System.Recycle.DeletedFrom") ?? "";
            if (!Path.Combine(from, (string)item.Name).Equals(originalPath, StringComparison.OrdinalIgnoreCase)) continue;
            var deleted = item.ExtendedProperty("System.Recycle.DateDeleted") is DateTime d ? d : DateTime.MinValue;
            if (match is null || deleted > newest) (match, newest) = (item, deleted);
        }
        if (match is null) return false;
        match.InvokeVerb("undelete");
        return File.Exists(originalPath);
    }

    /// <summary>Permanently deletes everything in the Recycle Bin. Only call after the user confirms.</summary>
    public static void Empty()
    {
        var hr = SHEmptyRecycleBin(IntPtr.Zero, null, SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND);
        // S_OK, or E_UNEXPECTED (0x8000FFFF) when it was already empty.
        if (hr != 0 && hr != unchecked((int)0x8000FFFF)) Marshal.ThrowExceptionForHR(hr);
    }
}
