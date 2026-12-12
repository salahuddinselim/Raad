using Raad.Core;
using Microsoft.Win32;

namespace Raad.Tests;

/// <summary>Runs against a scratch registry key and folder, never the real startup settings.</summary>
public sealed class StartupManagerTests : IDisposable
{
    private const string Base = @"Software\Microsoft\Windows\CurrentVersion\";
    private readonly string _scratch = @"Software\RaadTests_" + Guid.NewGuid().ToString("N");
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "RaadStartup_" + Guid.NewGuid().ToString("N"));
    private readonly StartupManager _manager;

    public StartupManagerTests()
    {
        Directory.CreateDirectory(_folder);
        _manager = new StartupManager(Registry.CurrentUser, _scratch + @"\", _folder);
        using var run = Registry.CurrentUser.CreateSubKey(_scratch + @"\" + Base + "Run");
        run.SetValue("Docker Desktop", @"C:\docker.exe");
        run.SetValue("OneDrive", @"C:\onedrive.exe /background");
        run.SetValue("Raad", @"C:\raad.exe");
        File.WriteAllText(Path.Combine(_folder, "AnyDesk.lnk"), "");
        File.WriteAllText(Path.Combine(_folder, "desktop.ini"), "");
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_scratch, throwOnMissingSubKey: false);
        Directory.Delete(_folder, recursive: true);
    }

    private StartupEntry Entry(string name) => _manager.List().Single(e => e.Name == name);

    [Fact]
    public void Lists_registry_and_folder_entries_enabled_by_default_without_itself()
    {
        var entries = _manager.List();

        Assert.Equal(["AnyDesk.lnk", "Docker Desktop", "OneDrive"], entries.Select(e => e.Name).Order());
        Assert.All(entries, e => Assert.True(e.Enabled));
        Assert.Equal("AnyDesk", Entry("AnyDesk.lnk").DisplayName);
        Assert.Equal(StartupSource.StartupFolder, Entry("AnyDesk.lnk").Source);
    }

    [Theory]
    [InlineData("MicrosoftEdgeAutoLaunch_8F67DA17", "Microsoft Edge (opens at login)")]
    [InlineData("GoogleChromeAutoLaunch_BCEA2432", "Google Chrome (opens at login)")]
    [InlineData("electron.app.LM Studio", "LM Studio")]
    [InlineData("Docker Desktop", "Docker Desktop")]
    public void Machine_style_names_get_readable_display_names(string name, string expected)
    {
        Assert.Equal(expected, new StartupEntry(name, "", StartupSource.Registry, true).DisplayName);
    }

    [Fact]
    public void Disable_and_enable_round_trip_using_task_manager_format()
    {
        _manager.SetEnabled(Entry("Docker Desktop"), false);
        Assert.False(Entry("Docker Desktop").Enabled);
        Assert.True(Entry("OneDrive").Enabled);

        using (var approved = Registry.CurrentUser.OpenSubKey(_scratch + @"\" + Base + @"Explorer\StartupApproved\Run")!)
        {
            var value = (byte[])approved.GetValue("Docker Desktop")!;
            Assert.Equal(12, value.Length);
            Assert.Equal(3, value[0]);
        }

        _manager.SetEnabled(Entry("Docker Desktop"), true);
        Assert.True(Entry("Docker Desktop").Enabled);
    }

    [Fact]
    public void Folder_entries_can_be_disabled()
    {
        _manager.SetEnabled(Entry("AnyDesk.lnk"), false);
        Assert.False(Entry("AnyDesk.lnk").Enabled);
        Assert.True(File.Exists(Path.Combine(_folder, "AnyDesk.lnk")));
    }

    [Fact]
    public void Enforce_turns_re_enabled_blocked_entries_back_off()
    {
        var fixedNames = _manager.Enforce(["docker desktop", "AnyDesk.lnk", "NotInstalled"]);

        Assert.Equal(["Docker Desktop", "AnyDesk"], fixedNames);
        Assert.False(Entry("Docker Desktop").Enabled);
        Assert.False(Entry("AnyDesk.lnk").Enabled);
        Assert.True(Entry("OneDrive").Enabled);
        Assert.Empty(_manager.Enforce(["Docker Desktop"]));
    }

    [Fact]
    public void Run_at_login_adds_and_removes_own_entry()
    {
        using var run = Registry.CurrentUser.OpenSubKey(_scratch + @"\" + Base + "Run")!;

        _manager.SetRunAtLogin(true, @"C:\Apps\Raad.exe");
        Assert.Equal("\"C:\\Apps\\Raad.exe\" --background", run.GetValue("Raad"));

        _manager.SetRunAtLogin(false, @"C:\Apps\Raad.exe");
        Assert.Null(run.GetValue("Raad"));
    }
}
