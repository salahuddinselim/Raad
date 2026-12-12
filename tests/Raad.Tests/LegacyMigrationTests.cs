using Raad.Core;

namespace Raad.Tests;

public sealed class LegacyMigrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "RaadMigrate_" + Guid.NewGuid().ToString("N"));
    private string Old => Path.Combine(_root, "Boost");
    private string New => Path.Combine(_root, "Raad");

    public LegacyMigrationTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Moves_Boosts_data_folder_with_everything_in_it()
    {
        Directory.CreateDirectory(Old);
        File.WriteAllText(Path.Combine(Old, "settings.json"), "{}");
        File.WriteAllText(Path.Combine(Old, "activity.log"), "old log");

        Assert.True(LegacyMigration.MoveData(Old, New));
        Assert.False(Directory.Exists(Old));
        Assert.Equal("old log", File.ReadAllText(Path.Combine(New, "activity.log")));
        Assert.True(File.Exists(Path.Combine(New, "settings.json")));
    }

    [Fact]
    public void Never_overwrites_Raads_own_data()
    {
        Directory.CreateDirectory(Old);
        File.WriteAllText(Path.Combine(Old, "activity.log"), "old");
        Directory.CreateDirectory(New);
        File.WriteAllText(Path.Combine(New, "activity.log"), "new");

        Assert.False(LegacyMigration.MoveData(Old, New));
        Assert.Equal("new", File.ReadAllText(Path.Combine(New, "activity.log")));
        Assert.True(Directory.Exists(Old)); // left alone
    }

    [Fact]
    public void Does_nothing_on_a_fresh_install() => Assert.False(LegacyMigration.MoveData(Old, New));

    [Fact]
    public void Swaps_the_old_name_in_never_close()
    {
        var settings = new Settings { NeverClose = ["explorer", "Boost", "Code"] };
        Assert.True(LegacyMigration.RenameInSettings(settings));
        Assert.Equal(["explorer", "Raad", "Code"], settings.NeverClose);
        Assert.False(LegacyMigration.RenameInSettings(settings)); // second time: nothing to do
    }

    [Fact]
    public void Does_not_list_Raad_twice()
    {
        var settings = new Settings { NeverClose = ["Raad", "boost"] };
        Assert.True(LegacyMigration.RenameInSettings(settings));
        Assert.Equal(["Raad"], settings.NeverClose);
    }

    [Theory]
    [InlineData(@"""C:\Users\A\AppData\Local\Programs\Boost\Boost.exe"" --background", true)]
    [InlineData(@"C:\Games\Boost\BoostLauncher.exe", false)]        // some other program called Boost
    [InlineData(@"""C:\Program Files\Turbo\Boost.exe""", false)]
    [InlineData(null, false)]
    public void Only_removes_Boosts_own_startup_entry(string? command, bool expected) =>
        Assert.Equal(expected, LegacyMigration.IsOldStartupCommand(command));
}
