using System.IO.Enumeration;

namespace Raad.Core;

public sealed record LargeFile(string Path, long Bytes, DateTime LastWriteUtc)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? "";
}

/// <summary>
/// Finds the biggest files under a folder. Windows, program and app-data folders (including hidden and dot-folders)
/// are skipped, so everything
/// it returns is a file the user put there (videos, downloads, disk images, old backups).
/// </summary>
public static class LargeFileFinder
{
    /// <summary>Folder names skipped wherever they appear: system areas and app data.</summary>
    private static readonly HashSet<string> SkippedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "$Recycle.Bin", "System Volume Information", "$WinREAgent", "$SysReset", "$Windows.~BT", "$Windows.~WS",
        "Windows.old", "Recovery", "AppData", "WindowsApps", "Config.Msi",
    };

    /// <summary>System and program folders on this PC, skipped by <see cref="Find(string, long, int, CancellationToken)"/>.</summary>
    public static IReadOnlyList<string> SystemFolders { get; } = new[]
    {
        Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
        Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.LocalApplicationData,
        Environment.SpecialFolder.ApplicationData,
    }.Select(Environment.GetFolderPath).Where(p => p.Length > 0).ToList();

    public static IReadOnlyList<LargeFile> Find(string root, long minBytes, int max, CancellationToken cancel) =>
        Find(root, minBytes, max, SystemFolders, cancel);

    /// <summary>
    /// The <paramref name="max"/> largest files of at least <paramref name="minBytes"/> under <paramref name="root"/>,
    /// biggest first. Never follows links or junctions. Hidden system files (pagefile, hiberfil) are skipped.
    /// </summary>
    public static IReadOnlyList<LargeFile> Find(string root, long minBytes, int max, IEnumerable<string> skipFolders, CancellationToken cancel)
    {
        if (!Directory.Exists(root) || max <= 0) return [];
        var skip = new HashSet<string>(skipFolders.Select(Path.TrimEndingDirectorySeparator), StringComparer.OrdinalIgnoreCase);

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint, // never follow junctions or symlinks
        };

        var files = new FileSystemEnumerable<LargeFile>(root,
            (ref FileSystemEntry e) => new LargeFile(e.ToFullPath(), e.Length, e.LastWriteTimeUtc.UtcDateTime), options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) =>
                !e.IsDirectory && e.Length >= minBytes
                && (e.Attributes & (FileAttributes.System | FileAttributes.Hidden)) != (FileAttributes.System | FileAttributes.Hidden),
            ShouldRecursePredicate = (ref FileSystemEntry e) =>
            {
                cancel.ThrowIfCancellationRequested();
                // Dot-folders (.local, .vscode, .nuget) and hidden folders (ProgramData) hold app data, not the user's files.
                return !(e.FileName.Length > 0 && e.FileName[0] == '.') && (e.Attributes & FileAttributes.Hidden) == 0
                    && !SkippedNames.Contains(e.FileName.ToString()) && !skip.Contains(e.ToFullPath());
            },
        };

        // Keep only the biggest `max` in a min-heap, so memory stays small on a full drive.
        var heap = new PriorityQueue<LargeFile, long>();
        foreach (var file in files)
        {
            if (heap.Count < max) heap.Enqueue(file, file.Bytes);
            else if (file.Bytes > heap.Peek().Bytes) heap.EnqueueDequeue(file, file.Bytes);
        }

        var result = new List<LargeFile>(heap.Count);
        while (heap.Count > 0) result.Add(heap.Dequeue());
        result.Reverse();
        return result;
    }
}
