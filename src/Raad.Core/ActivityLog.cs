using System.Collections.ObjectModel;

namespace Raad.Core;

/// <summary>What Raad did, newest first. Kept in memory for the dashboard and appended to a file.</summary>
public sealed class ActivityLog
{
    private const int Max = 200;
    private readonly string? _file;

    public ObservableCollection<string> Entries { get; } = [];

    public ActivityLog(string? file)
    {
        _file = file;
        if (file is null || !File.Exists(file)) return;

        try
        {
            // Keep the file short: only the newest entries survive a restart.
            var lines = File.ReadAllLines(file).TakeLast(Max).ToArray();
            File.WriteAllLines(file, lines);
            foreach (var line in lines.Reverse()) Entries.Add(line);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Add(string message)
    {
        var line = $"{DateTime.Now:MMM d HH:mm}  {message}";
        Entries.Insert(0, line);
        if (Entries.Count > Max) Entries.RemoveAt(Max);

        if (_file is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.AppendAllText(_file, line + Environment.NewLine);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The log is best-effort: it is called from error handlers and must never throw.
        }
    }
}
