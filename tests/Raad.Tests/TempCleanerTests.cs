using System.Diagnostics;
using Raad.Core;

namespace Raad.Tests;

public sealed class TempCleanerTests : IDisposable
{
    private static readonly TimeSpan Day = TimeSpan.FromHours(24);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "RaadTests_" + Guid.NewGuid().ToString("N"));
    private readonly string _outside = Path.Combine(Path.GetTempPath(), "RaadTestsOutside_" + Guid.NewGuid().ToString("N"));

    public TempCleanerTests()
    {
        Directory.CreateDirectory(_root);
        Directory.CreateDirectory(_outside);
    }

    public void Dispose()
    {
        // Remove the junction first so deleting _root cannot reach _outside.
        var link = Path.Combine(_root, "link");
        if (Directory.Exists(link)) Directory.Delete(link);
        Directory.Delete(_root, recursive: true);
        Directory.Delete(_outside, recursive: true);
    }

    private static string WriteFile(string path, int bytes, TimeSpan age)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        File.SetCreationTimeUtc(path, DateTime.UtcNow - age);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow - age);
        return path;
    }

    [Fact]
    public void Deletes_old_files_keeps_recent_ones_and_reports_bytes()
    {
        var old = WriteFile(Path.Combine(_root, "old.tmp"), 100, TimeSpan.FromDays(2));
        var oldNested = WriteFile(Path.Combine(_root, "sub", "old.tmp"), 50, TimeSpan.FromDays(2));
        var fresh = WriteFile(Path.Combine(_root, "fresh.tmp"), 10, TimeSpan.FromHours(1));

        var freed = TempCleaner.Clean(_root, Day, DateTime.UtcNow);

        Assert.Equal(150, freed);
        Assert.False(File.Exists(old));
        Assert.False(File.Exists(oldNested));
        Assert.True(File.Exists(fresh));
    }

    [Fact]
    public void Removes_old_empty_folders()
    {
        var empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(empty);
        Directory.SetCreationTimeUtc(empty, DateTime.UtcNow.AddDays(-2));
        Directory.SetLastWriteTimeUtc(empty, DateTime.UtcNow.AddDays(-2));

        TempCleaner.Clean(_root, Day, DateTime.UtcNow);

        Assert.False(Directory.Exists(empty));
    }

    [Fact]
    public void Skips_files_in_use()
    {
        var locked = WriteFile(Path.Combine(_root, "locked.tmp"), 10, TimeSpan.FromDays(2));
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(0, TempCleaner.Clean(_root, Day, DateTime.UtcNow));
        }
        Assert.True(File.Exists(locked));
    }

    [Fact]
    public void Never_follows_a_junction_out_of_the_folder()
    {
        var precious = WriteFile(Path.Combine(_outside, "precious.txt"), 10, TimeSpan.FromDays(30));
        var link = Path.Combine(_root, "link");
        using (var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{_outside}\"")
               { CreateNoWindow = true, UseShellExecute = false })!)
        {
            mklink.WaitForExit();
        }
        Assert.True(Directory.Exists(link), "test setup: junction was not created");

        TempCleaner.Clean(_root, Day, DateTime.UtcNow);

        Assert.True(File.Exists(precious));
    }

    [Fact]
    public void Keeps_freshly_extracted_files_that_carry_an_old_write_time()
    {
        var extracted = WriteFile(Path.Combine(_root, "from-zip.docx"), 10, TimeSpan.FromDays(400));
        File.SetCreationTimeUtc(extracted, DateTime.UtcNow.AddMinutes(-5));

        TempCleaner.Clean(_root, Day, DateTime.UtcNow);

        Assert.True(File.Exists(extracted));
    }

    [Fact]
    public void Refuses_drive_roots_and_personal_folders()
    {
        // Checks the guard directly: calling Clean on these would be destructive if the guard were broken.
        Assert.True(TempCleaner.IsUnsafeRoot(Path.GetPathRoot(_root)!));
        Assert.True(TempCleaner.IsUnsafeRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Assert.True(TempCleaner.IsUnsafeRoot(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) + @"\"));
        Assert.True(TempCleaner.IsUnsafeRoot(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
        Assert.False(TempCleaner.IsUnsafeRoot(Path.GetTempPath()));
        Assert.False(TempCleaner.IsUnsafeRoot(_root));
    }

    [Fact]
    public void Missing_folder_frees_nothing()
    {
        Assert.Equal(0, TempCleaner.Clean(Path.Combine(_root, "nope"), Day, DateTime.UtcNow));
    }
}
