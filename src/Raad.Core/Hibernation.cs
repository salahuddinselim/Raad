using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Raad.Core;

/// <summary>
/// Off: no hibernation file, no Hibernate, no Fast Startup.
/// Reduced: a smaller file that only powers Fast Startup (no Hibernate option).
/// Full: Hibernate and Fast Startup, with the biggest file.
/// </summary>
public enum HibernationMode { Off, Reduced, Full }

public sealed record HibernationStatus(HibernationMode Mode, long FileBytes, bool FastStartup, bool HasBattery, long RamBytes)
{
    /// <summary>A laptop needs Hibernate to save work when the battery runs out; a desktop is better off without the file.</summary>
    public HibernationMode Recommended => HasBattery ? HibernationMode.Full : HibernationMode.Off;

    public bool IsRecommended => Mode == Recommended;

    /// <summary>Roughly how big the file would be in <paramref name="mode"/>: Windows sizes it at 40% (full) or 20% (reduced) of RAM.</summary>
    public long EstimatedBytes(HibernationMode mode) => mode switch
    {
        HibernationMode.Full => (long)(RamBytes * 0.40),
        HibernationMode.Reduced => (long)(RamBytes * 0.20),
        _ => 0,
    };
}

/// <summary>Everything the user should know before a change: what happens, the risks, and how to undo it.</summary>
public sealed record HibernationChange(string WhatHappens, IReadOnlyList<string> Risks, string UndoInRaad, string UndoCommand)
{
    public string ToMessage() =>
        "WHAT WILL HAPPEN\n" + WhatHappens
        + "\n\nRISKS\n" + string.Join("\n", Risks.Select(r => "•  " + r))
        + "\n\nHOW TO UNDO\n" + UndoInRaad
        + "\nWithout Raad: open Terminal (Admin) and run\n    " + UndoCommand;
}

public static class Hibernation
{
    private static string Gb(long bytes) => $"{bytes / (double)(1L << 30):0.#} GB";

    /// <summary>What switching from the current state to <paramref name="to"/> does, what can go wrong, and how to go back.</summary>
    public static HibernationChange Describe(HibernationStatus now, HibernationMode to)
    {
        var current = Math.Max(now.FileBytes, now.EstimatedBytes(now.Mode));
        var what = to switch
        {
            HibernationMode.Off => $"Windows deletes the hibernation file (hiberfil.sys){(current > 0 ? $", freeing about {Gb(current)}" : "")}. "
                + "Hibernate, hybrid sleep and Fast Startup are turned off.",
            HibernationMode.Reduced => $"The hibernation file becomes about {Gb(now.EstimatedBytes(to))}. "
                + "Fast Startup keeps working; Hibernate and hybrid sleep are turned off.",
            _ => $"The hibernation file becomes about {Gb(now.EstimatedBytes(to))}. Hibernate, hybrid sleep and Fast Startup all work.",
        };

        var risks = new List<string>();
        if (to != HibernationMode.Full)
        {
            risks.Add("The Hibernate option disappears from the power menu.");
            risks.Add(now.HasBattery
                ? "If your battery runs out while the laptop is asleep, any unsaved work is lost. Save your work before closing the lid."
                : "If the power goes out while the PC is asleep, any unsaved work is lost (hybrid sleep can no longer save it).");
        }
        if (to == HibernationMode.Off)
            risks.Add("Starting up after a full shut down may take a few seconds longer. Restart is not affected.");
        if (to != HibernationMode.Off)
        {
            if (to > now.Mode) risks.Add($"It uses about {Gb(now.EstimatedBytes(to))} of space on your Windows drive.");
            risks.Add("With Fast Startup on, Shut down doesn't fully reset Windows: use Restart after updates or driver problems. "
                + "If you dual-boot another system, don't change Windows' drive from it.");
        }

        return new HibernationChange(what, risks,
            $"In Raad: choose \"{Name(now.Mode)}\" under Hibernation and click Apply.",
            ManualCommand(now.Mode));
    }

    /// <summary>
    /// The line a person can type into Terminal (Admin) to get to <paramref name="mode"/>.
    /// Uses "; " because Windows PowerShell 5.1, the usual admin terminal, has no "&amp;&amp;".
    /// </summary>
    public static string ManualCommand(HibernationMode mode) => Commands(mode).Replace(" && ", "; ");

    private const string PowerKey = @"SYSTEM\CurrentControlSet\Control\Power";
    private const string SessionPowerKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Power";
    private const int ErrorCancelled = 1223; // the user said No to the permission prompt

    /// <summary>
    /// The mode from the registry: HibernateEnabled (0/1) and HiberFileType (1 = reduced, 2 = full).
    /// When HiberFileType is missing Windows uses a full file.
    /// </summary>
    public static HibernationMode ModeFrom(int? hibernateEnabled, int? hiberFileType) =>
        hibernateEnabled is null or 0 ? HibernationMode.Off
        : hiberFileType == 1 ? HibernationMode.Reduced
        : HibernationMode.Full;

    /// <summary>The powercfg commands that switch to <paramref name="mode"/>, joined for one elevated cmd.exe.</summary>
    public static string Commands(HibernationMode mode) => mode switch
    {
        HibernationMode.Off => "powercfg /hibernate off",
        HibernationMode.Reduced => "powercfg /hibernate on && powercfg /hibernate /type reduced",
        HibernationMode.Full => "powercfg /hibernate on && powercfg /hibernate /type full",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    public static string Name(HibernationMode mode) => mode switch
    {
        HibernationMode.Off => "Off",
        HibernationMode.Reduced => "Fast Startup only",
        _ => "Full",
    };

    public static HibernationStatus Query()
    {
        using var power = Registry.LocalMachine.OpenSubKey(PowerKey);
        using var session = Registry.LocalMachine.OpenSubKey(SessionPowerKey);
        var mode = ModeFrom(power?.GetValue("HibernateEnabled") as int?, power?.GetValue("HiberFileType") as int?);
        // Fast Startup needs both its own switch (on unless set to 0) and a hibernation file.
        var fastStartup = mode != HibernationMode.Off && session?.GetValue("HiberbootEnabled") as int? != 0;
        return new HibernationStatus(mode, FileBytes(), fastStartup, HasBattery(), RamBytes());
    }

    /// <summary>
    /// Switches to <paramref name="mode"/>. Windows asks the user for permission first.
    /// Throws OperationCanceledException when they decline, InvalidOperationException when powercfg fails.
    /// </summary>
    public static async Task ApplyAsync(HibernationMode mode)
    {
        var start = new ProcessStartInfo("cmd.exe", $"/c {Commands(mode)}")
        {
            UseShellExecute = true, // required for Verb = runas
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException("powercfg could not be started.");
        }
        catch (Win32Exception e) when (e.NativeErrorCode == ErrorCancelled)
        {
            throw new OperationCanceledException("Permission was not given.", e);
        }
        using (process)
        {
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"powercfg stopped with error {process.ExitCode}. Another program may be blocking the change.");
        }
    }

    private static long FileBytes()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory)!;
        try
        {
            // hiberfil.sys is hidden, system and locked: read its size from the folder listing, not by opening it.
            var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true };
            return new DirectoryInfo(root).EnumerateFiles("hiberfil.sys", options).FirstOrDefault()?.Length ?? 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static long RamBytes()
    {
        var status = new Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        return Native.GlobalMemoryStatusEx(ref status) ? (long)status.ullTotalPhys : 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    /// <summary>BatteryFlag 128 means no system battery; 255 means unknown, treated as a desktop.</summary>
    private static bool HasBattery() =>
        GetSystemPowerStatus(out var s) && s.BatteryFlag is not (128 or 255);
}
