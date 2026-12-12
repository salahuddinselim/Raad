using Microsoft.Win32;

namespace Raad.Core;

public enum StartupSource { Registry, StartupFolder }

public sealed record StartupEntry(string Name, string Command, StartupSource Source, bool Enabled)
{
    public string DisplayName => Source == StartupSource.StartupFolder ? Path.GetFileNameWithoutExtension(Name) : Friendly(Name);

    /// <summary>Browsers and Electron apps register machine-style names; show what they actually are.</summary>
    private static string Friendly(string name) => name switch
    {
        _ when name.StartsWith("MicrosoftEdgeAutoLaunch", StringComparison.OrdinalIgnoreCase) => "Microsoft Edge (opens at login)",
        _ when name.StartsWith("GoogleChromeAutoLaunch", StringComparison.OrdinalIgnoreCase) => "Google Chrome (opens at login)",
        _ when name.StartsWith("electron.app.", StringComparison.OrdinalIgnoreCase) => name["electron.app.".Length..],
        _ => name,
    };
}

/// <summary>
/// Per-user startup apps (HKCU Run and the user Startup folder). On/off is stored in the same
/// StartupApproved values Task Manager uses, so changes are visible and reversible there.
/// </summary>
public sealed class StartupManager
{
    public const string SelfName = "Raad";
    private const string Base = @"Software\Microsoft\Windows\CurrentVersion\";

    private readonly RegistryKey _hive;
    private readonly string _prefix;
    private readonly string _startupFolder;

    public StartupManager()
        : this(Registry.CurrentUser, "", Environment.GetFolderPath(Environment.SpecialFolder.Startup)) { }

    /// <param name="prefix">Prepended to registry paths; lets tests use a scratch key.</param>
    public StartupManager(RegistryKey hive, string prefix, string startupFolder)
    {
        _hive = hive;
        _prefix = prefix;
        _startupFolder = startupFolder;
    }

    private string RunPath => _prefix + Base + "Run";

    private string ApprovedPath(StartupSource source) =>
        _prefix + Base + @"Explorer\StartupApproved\" + (source == StartupSource.Registry ? "Run" : "StartupFolder");

    public IReadOnlyList<StartupEntry> List()
    {
        var entries = new List<StartupEntry>();

        using (var run = _hive.OpenSubKey(RunPath))
        {
            foreach (var name in run?.GetValueNames() ?? [])
            {
                if (name.Length == 0 || name.Equals(SelfName, StringComparison.OrdinalIgnoreCase)) continue;
                var command = run!.GetValue(name)?.ToString() ?? "";
                entries.Add(new StartupEntry(name, command, StartupSource.Registry, IsEnabled(StartupSource.Registry, name)));
            }
        }

        if (Directory.Exists(_startupFolder))
        {
            foreach (var path in Directory.EnumerateFiles(_startupFolder))
            {
                var file = Path.GetFileName(path);
                if (file.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                entries.Add(new StartupEntry(file, path, StartupSource.StartupFolder, IsEnabled(StartupSource.StartupFolder, file)));
            }
        }

        return entries;
    }

    public void SetEnabled(StartupEntry entry, bool enabled)
    {
        // Byte 0: even = on, odd = off. When off, bytes 4-11 hold the time it was turned off.
        var value = new byte[12];
        value[0] = (byte)(enabled ? 2 : 3);
        if (!enabled) BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(value, 4);

        using var key = _hive.CreateSubKey(ApprovedPath(entry.Source));
        key.SetValue(entry.Name, value, RegistryValueKind.Binary);
    }

    /// <summary>Turns blocked entries back off if something re-enabled them. Returns their names.</summary>
    public IReadOnlyList<string> Enforce(IEnumerable<string> blocked)
    {
        var blockedSet = new HashSet<string>(blocked, StringComparer.OrdinalIgnoreCase);
        var fixedNames = new List<string>();
        foreach (var entry in List().Where(e => e.Enabled && blockedSet.Contains(e.Name)))
        {
            SetEnabled(entry, false);
            fixedNames.Add(entry.DisplayName);
        }
        return fixedNames;
    }

    /// <summary>Adds or removes Raad's own entry in the Run key.</summary>
    public void SetRunAtLogin(bool enabled, string exePath)
    {
        using var run = _hive.CreateSubKey(RunPath);
        if (enabled) run.SetValue(SelfName, $"\"{exePath}\" --background");
        else run.DeleteValue(SelfName, throwOnMissingValue: false);
    }

    private bool IsEnabled(StartupSource source, string name)
    {
        using var key = _hive.OpenSubKey(ApprovedPath(source));
        return key?.GetValue(name) is not byte[] { Length: > 0 } value || (value[0] & 1) == 0;
    }
}
