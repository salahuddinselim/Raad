using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Raad.Core;

public sealed record InstalledProgram(string Name, string? Publisher, string? Version, long SizeBytes, string UninstallCommand, bool ForAllUsers)
{
    public string Details => string.Join("  ·  ", new[] { Publisher, Version }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

/// <summary>
/// Desktop programs listed in Settings → Apps (the Uninstall registry keys). Raad never removes them itself:
/// it starts the program's own uninstaller, which asks for admin rights when the program needs them.
/// </summary>
public sealed partial class InstalledPrograms
{
    private const string UninstallPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

    private readonly (RegistryKey Hive, bool AllUsers)[] _sources;
    private readonly string _prefix;

    public InstalledPrograms()
        : this([(Registry.CurrentUser, false),
                (RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64), true),
                (RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32), true)], "") { }

    /// <param name="prefix">Prepended to registry paths; lets tests use a scratch key.</param>
    public InstalledPrograms((RegistryKey Hive, bool AllUsers)[] sources, string prefix)
    {
        _sources = sources;
        _prefix = prefix;
    }

    public IReadOnlyList<InstalledProgram> List()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<InstalledProgram>();

        foreach (var (hive, allUsers) in _sources)
        {
            using var root = hive.OpenSubKey(_prefix + UninstallPath);
            if (root is null) continue;

            foreach (var keyName in root.GetSubKeyNames())
            {
                try
                {
                    using var key = root.OpenSubKey(keyName);
                    if (key is null) continue;
                    var program = Read(key, allUsers);
                    if (program is not null && seen.Add(program.Name + "|" + program.Version)) list.Add(program);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            }
        }

        return list.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static InstalledProgram? Read(RegistryKey key, bool allUsers)
    {
        var name = (key.GetValue("DisplayName") as string)?.Trim();
        var uninstall = (key.GetValue("UninstallString") as string)?.Trim();
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(uninstall)) return null;

        // Parts of other programs, Windows updates and hidden components are not shown in Settings either.
        if (key.GetValue("SystemComponent") is 1) return null;
        if (key.GetValue("ParentKeyName") is string) return null;
        if (key.GetValue("ReleaseType") is string release
            && release is "Update" or "Hotfix" or "Security Update" or "Service Pack") return null;

        var sizeKb = key.GetValue("EstimatedSize") is int kb ? kb : 0;
        return new InstalledProgram(name, key.GetValue("Publisher") as string, key.GetValue("DisplayVersion") as string,
            sizeKb * 1024L, uninstall, allUsers);
    }

    /// <summary>Splits an UninstallString into the program and its arguments. MSI installs are switched from repair (/I) to remove (/X).</summary>
    public static (string File, string Arguments) ParseCommand(string command)
    {
        command = command.Trim();
        string file, args;

        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            file = end < 0 ? command.Trim('"') : command[1..end];
            args = end < 0 ? "" : command[(end + 1)..].Trim();
        }
        else if (command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) is var exe and >= 0)
        {
            file = command[..(exe + 4)];
            args = command[(exe + 4)..].Trim();
        }
        else
        {
            var space = command.IndexOf(' ');
            file = space < 0 ? command : command[..space];
            args = space < 0 ? "" : command[(space + 1)..].Trim();
        }

        if (Path.GetFileNameWithoutExtension(file).Equals("msiexec", StringComparison.OrdinalIgnoreCase))
            args = MsiInstallSwitch().Replace(args, "/X{");

        return (file, args);
    }

    /// <summary>Starts the program's own uninstaller. Throws if it cannot be started.</summary>
    public static void StartUninstaller(InstalledProgram program)
    {
        var (file, args) = ParseCommand(program.UninstallCommand);
        using var _ = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true });
    }

    [GeneratedRegex(@"/I\s*\{", RegexOptions.IgnoreCase)]
    private static partial Regex MsiInstallSwitch();
}
