using Microsoft.Win32;

namespace Raad.Core;

/// <summary>
/// Raad was called Boost until version 3.0. On the first run after the rename this carries over what Boost left
/// behind, so nothing is lost: the data folder (settings, activity log, memory history), the old name in the
/// "never close" list, and Boost's own "start when I sign in" entry.
/// </summary>
public static class LegacyMigration
{
    public const string OldName = "Boost";
    public const string NewName = "Raad";

    /// <summary>
    /// Moves <paramref name="oldDir"/> to <paramref name="newDir"/> when the old one exists and Raad has no data yet.
    /// Returns true when it moved. Never overwrites Raad's own data.
    /// </summary>
    public static bool MoveData(string oldDir, string newDir)
    {
        if (!Directory.Exists(oldDir) || Directory.Exists(newDir)) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(newDir)!);
        Directory.Move(oldDir, newDir);
        return true;
    }

    /// <summary>Replaces the old app name in "never offer to close" with the new one. Returns true when it changed.</summary>
    public static bool RenameInSettings(Settings settings)
    {
        var list = settings.NeverClose;
        var index = list.FindIndex(n => n.Equals(OldName, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return false;
        if (list.Any(n => n.Equals(NewName, StringComparison.OrdinalIgnoreCase))) list.RemoveAt(index);
        else list[index] = NewName;
        return true;
    }

    /// <summary>
    /// True for a Run-key command that starts the old Boost.exe, so only Boost's own entry is ever removed,
    /// never another program that happens to be called Boost.
    /// </summary>
    public static bool IsOldStartupCommand(string? command) =>
        command is not null && command.Contains(@"\Boost\Boost.exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>Removes Boost's own "start when I sign in" entry. Raad adds its own on start.</summary>
    public static bool RemoveOldStartupEntry()
    {
        using var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
        if (run is null || !IsOldStartupCommand(run.GetValue(OldName) as string)) return false;
        run.DeleteValue(OldName, throwOnMissingValue: false);
        return true;
    }
}
