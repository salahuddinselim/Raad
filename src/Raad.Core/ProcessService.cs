using System.ComponentModel;
using System.Diagnostics;

namespace Raad.Core;

public sealed class ProcessService
{
    private readonly int _session = CurrentSession();
    private readonly int _self = Environment.ProcessId;

    private static int CurrentSession()
    {
        using var self = Process.GetCurrentProcess();
        return self.SessionId;
    }

    /// <summary>Memory use of every process in the user's session (other sessions are Windows itself).</summary>
    public IReadOnlyList<(string Name, long Bytes)> Snapshot()
    {
        var list = new List<(string, long)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.SessionId == _session && p.Id != _self)
                        list.Add((p.ProcessName, p.WorkingSet64));
                }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception)
                {
                    // exited or inaccessible: skip
                }
            }
        }
        return list;
    }

    /// <summary>Asks the app's windows to close, so it can offer to save. False if it has no window.</summary>
    public bool CloseWindows(string name)
    {
        var processes = Process.GetProcessesByName(name);
        var asked = 0;
        foreach (var p in processes)
        {
            using (p)
            {
                try
                {
                    if (p.MainWindowHandle != IntPtr.Zero && p.CloseMainWindow()) asked++;
                }
                catch (InvalidOperationException) { }
            }
        }
        return asked > 0;
    }

    /// <summary>Ends every process of the app. Unsaved work in it is lost: only call after the user confirms.</summary>
    public string End(string name)
    {
        var processes = Process.GetProcessesByName(name);
        try
        {
            if (processes.Length == 0) return $"{name} was not running";

            var ended = 0;
            foreach (var p in processes)
            {
                try
                {
                    p.Kill(entireProcessTree: true);
                    ended++;
                }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
            }
            return ended > 0 ? $"Closed {name}" : $"Could not close {name} (it may need admin rights)";
        }
        finally
        {
            foreach (var p in processes) p.Dispose();
        }
    }

    /// <summary>
    /// Asks Windows to page out unused memory of background processes in the user's session.
    /// Nothing is closed; the foreground app is left alone. Returns how many were trimmed.
    /// </summary>
    public int TrimBackground()
    {
        // Skip every process of the foreground app (e.g. all of Chrome), not just the one owning the window.
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var foregroundId);
        string? foregroundName = null;
        try
        {
            using var fg = Process.GetProcessById(foregroundId);
            foregroundName = fg.ProcessName;
        }
        catch (ArgumentException) { }

        var trimmed = 0;
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.SessionId != _session || p.Id == _self || p.ProcessName == foregroundName) continue;
                }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception)
                {
                    continue;
                }

                var handle = Native.OpenProcess(Native.PROCESS_SET_QUOTA | Native.PROCESS_QUERY_LIMITED_INFORMATION, false, p.Id);
                if (handle == IntPtr.Zero) continue;
                try
                {
                    if (Native.EmptyWorkingSet(handle)) trimmed++;
                }
                finally
                {
                    Native.CloseHandle(handle);
                }
            }
        }
        return trimmed;
    }
}
