namespace Raad.Core;

public static class TempCleaner
{
    /// <summary>
    /// Deletes files under <paramref name="root"/> not written for <paramref name="minAge"/>, then
    /// empty folders. Never follows links or junctions, so nothing outside the folder is touched.
    /// Files in use are skipped. Returns the bytes freed.
    /// </summary>
    public static long Clean(string root, TimeSpan minAge, DateTime nowUtc)
    {
        if (!Directory.Exists(root) || IsUnsafeRoot(root)) return 0;

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint, // skipped entries are also not recursed into
        };

        long freed = 0;
        foreach (var path in Directory.EnumerateFiles(root, "*", options))
        {
            try
            {
                var file = new FileInfo(path);
                // Extracted or copied files keep an old write time; their creation time is new.
                if (nowUtc - Max(file.LastWriteTimeUtc, file.CreationTimeUtc) < minAge) continue;
                var length = file.Length;
                if (file.IsReadOnly) file.IsReadOnly = false;
                file.Delete();
                freed += length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        // Deepest folders first, so parents become empty before they are checked.
        var folders = Directory.EnumerateDirectories(root, "*", options).OrderByDescending(d => d.Length).ToList();
        foreach (var dir in folders)
        {
            try
            {
                // Emptying a folder just now updates its write time, so with no minimum age don't look at it.
                var age = nowUtc - Max(Directory.GetLastWriteTimeUtc(dir), Directory.GetCreationTimeUtc(dir));
                if ((minAge <= TimeSpan.Zero || age >= minAge) && !Directory.EnumerateFileSystemEntries(dir).Any())
                    Directory.Delete(dir);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        return freed;
    }

    /// <summary>Bytes <see cref="Clean"/> would free right now (files in use may still be skipped).</summary>
    public static long Measure(string root, TimeSpan minAge, DateTime nowUtc)
    {
        if (!Directory.Exists(root) || IsUnsafeRoot(root)) return 0;
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };

        long total = 0;
        foreach (var path in Directory.EnumerateFiles(root, "*", options))
        {
            try
            {
                var file = new FileInfo(path);
                if (nowUtc - Max(file.LastWriteTimeUtc, file.CreationTimeUtc) >= minAge) total += file.Length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return total;
    }

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    /// <summary>A misconfigured TEMP pointing at a drive root or a personal folder must never be cleaned.</summary>
    public static bool IsUnsafeRoot(string root)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (Path.GetPathRoot(full) is { } driveRoot && Path.TrimEndingDirectorySeparator(driveRoot).Equals(full, StringComparison.OrdinalIgnoreCase))
            return true;

        Environment.SpecialFolder[] personal =
        [
            Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.MyDocuments,
            Environment.SpecialFolder.Desktop, Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.Windows,
        ];
        return personal.Any(f => Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(f))
            .Equals(full, StringComparison.OrdinalIgnoreCase));
    }
}
