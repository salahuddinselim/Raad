using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Raad.Core;
using Microsoft.Win32;

namespace Raad;

public partial class OverviewPage : UserControl, IPage
{
    /// <summary>Rows are updated in place, so their bars glide to new values instead of refilling from empty.</summary>
    private abstract class LiveRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected void Set<T>(ref T field, T value, [CallerMemberName] string name = "")
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    private sealed class AppRow : LiveRow
    {
        private string _name = "", _count = "", _size = "";
        private double _share;
        public string Name { get => _name; set => Set(ref _name, value); }
        public string Count { get => _count; set => Set(ref _count, value); }
        public string Size { get => _size; set => Set(ref _size, value); }
        /// <summary>Memory as a share of the biggest app's, 0–100: the top app's bar is full.</summary>
        public double Share { get => _share; set => Set(ref _share, value); }
        public double Delay { get; init; }
    }

    private sealed class DriveRow : LiveRow
    {
        private string _title = "", _total = "", _free = "", _used = "";
        private double _usedPercent;
        private bool _low;
        public string Title { get => _title; set => Set(ref _title, value); }
        public string Total { get => _total; set => Set(ref _total, value); }
        public string Free { get => _free; set => Set(ref _free, value); }
        public string Used { get => _used; set => Set(ref _used, value); }
        public double UsedPercent { get => _usedPercent; set => Set(ref _usedPercent, value); }
        public bool Low { get => _low; set => Set(ref _low, value); }
        public double Delay { get; init; }
    }

    private sealed record IssueRow(HealthIssue Issue, string ActionText, string Points);

    private readonly ObservableCollection<AppRow> _apps = [];
    private readonly ObservableCollection<DriveRow> _driveRows = [];

    /// <summary>Makes <paramref name="rows"/> as long as <paramref name="count"/>, reusing the rows already shown.</summary>
    private static void Resize<T>(ObservableCollection<T> rows, int count, Func<int, T> create)
    {
        while (rows.Count > count) rows.RemoveAt(rows.Count - 1);
        while (rows.Count < count) rows.Add(create(rows.Count));
    }

    private Services _s = null!;
    private IReadOnlyList<DriveStatus> _drives = [];
    private int _tick;
    private bool _busy;
    private bool _healthBusy;

    public OverviewPage()
    {
        InitializeComponent();
        TopApps.ItemsSource = _apps;
        DriveList.ItemsSource = _driveRows;
        // One sample every 2 s: slide the live charts by one sample over that time instead of jumping.
        MemChart.ScrollStep = CpuChart.ScrollStep = 1.0 / (LiveStats.Slots - 1);
    }

    void IPage.Init(Services services)
    {
        _s = services;
        CpuDetail.Text = $"{CpuName()} · {Environment.ProcessorCount} threads";
    }

    void IPage.OnShown()
    {
        _tick = 0; // refresh everything on the next tick
        _ = TickAsync();
    }

    /// <summary>Sections rise in one after another and every ring, chart and bar plays again.</summary>
    public void PlayEntrance()
    {
        Motion.Stagger(Sections, stepMs: 70);
        Motion.ReplayAll(this);
    }

    /// <summary>Called every 2 s while the window is open, whichever page is showing, so the charts keep filling.</summary>
    public async Task TickAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var live = _s.Live;
            var memory = live.Memory;
            var cpu = live.Cpu;
            if (memory.TotalBytes == 0) return; // no sample yet

            Motion.CountTo(MemValue, Math.Round(memory.UsedPercent));
            MemDetail.Text = $"{Services.Size((long)(memory.TotalBytes - memory.AvailableBytes))} of {Services.Size((long)memory.TotalBytes)}";
            Motion.CountTo(CpuValue, Math.Round(cpu));
            MemChart.Points = Line(live.MemoryValues);
            CpuChart.Points = Line(live.CpuValues);

            if (!IsVisible) return;

            if (_tick % 15 == 0) // every 30 s
            {
                _drives = await Task.Run(Drives.List);
                Resize(_driveRows, _drives.Count, i => new DriveRow { Delay = 200 + i * 120 });
                for (var i = 0; i < _drives.Count; i++)
                {
                    var (d, row) = (_drives[i], _driveRows[i]);
                    row.Title = d.Title;
                    row.Total = Services.Size(d.TotalBytes);
                    row.Free = $"{Services.Size(d.FreeBytes)} free";
                    row.Used = $"{d.UsedPercent:0}% used";
                    row.UsedPercent = d.UsedPercent;
                    row.Low = d.IsLow(_s.Settings.LowDiskGb);
                }
                RefreshHistory();
                _ = RefreshHealthAsync(); // measuring junk can take a few seconds: don't hold up the charts
            }
            if (_tick % 3 == 0) // every 6 s
            {
                var snapshot = await Task.Run(_s.Processes.Snapshot);
                var top = ProcessGrouper.Top(snapshot, _s.Settings.NeverClose, 8);
                var biggest = Math.Max(1, top.Count > 0 ? top.Max(a => a.Bytes) : 1);
                Resize(_apps, top.Count, i => new AppRow { Delay = 150 + i * 60 });
                for (var i = 0; i < top.Count; i++)
                {
                    var (a, row) = (top[i], _apps[i]);
                    row.Name = a.Name;
                    row.Count = a.Count > 1 ? $"×{a.Count}" : "";
                    row.Size = Services.Size(a.Bytes);
                    row.Share = 100.0 * a.Bytes / biggest;
                }
            }
            UpdateHeadline(memory.UsedPercent);
            _tick++;
        }
        catch (Exception e)
        {
            // Called from a timer: a failed refresh must not take the app down. Try again next tick.
            System.Diagnostics.Debug.WriteLine($"Overview refresh failed: {e}");
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Newest sample at the right edge; the line grows in from the right while the buffer fills.</summary>
    private static List<Point> Line(double[] values)
    {
        var points = new List<Point>(values.Length);
        for (var i = 0; i < values.Length; i++)
            points.Add(new Point(1 - (values.Length - 1 - i) / (double)(LiveStats.Slots - 1), values[i]));
        return points;
    }

    private void RefreshHistory()
    {
        var now = DateTime.Now;
        var samples = _s.History.Samples;
        var points = new List<Point>(samples.Count + 8);
        DateTime? previous = null;
        foreach (var sample in samples)
        {
            if (previous is { } p && sample.Time - p > TimeSpan.FromMinutes(5))
                points.Add(new Point(0, double.NaN)); // PC was off or asleep: break the line
            points.Add(new Point(1 - (now - sample.Time) / MetricHistory.Window, sample.Value));
            previous = sample.Time;
        }
        DayChart.Points = points;

        PeakText.Text = _s.History.Peak(now) is { } peak && samples.Count > 1
            ? $"Busiest at {peak.Time:h:mm tt} ({peak.Value:0}%)"
            : "Building history. Raad records memory once a minute";

        Axis0.Text = $"{now.AddHours(-24):h tt} yesterday";
        Axis1.Text = $"{now.AddHours(-18):h tt}";
        Axis2.Text = $"{now.AddHours(-12):h tt}";
        Axis3.Text = $"{now.AddHours(-6):h tt}";
    }

    private async Task RefreshHealthAsync()
    {
        if (_healthBusy) return;
        _healthBusy = true;
        try
        {
            var junk = await _s.JunkBytesAsync(TimeSpan.FromMinutes(10));
            var startup = await Task.Run(() => _s.Startup.List()
                .Count(e => e.Enabled && !e.Name.Equals(StartupManager.SelfName, StringComparison.OrdinalIgnoreCase)));
            // The last minute, not one sample, so a brief spike doesn't swing the score.
            var memory = _s.Live.MemoryValues.TakeLast(30).DefaultIfEmpty(_s.Live.Memory.UsedPercent).Average();
            var report = HealthScore.Evaluate(new HealthInputs(memory, _drives,
                Services.SystemDrive.Name.TrimEnd('\\'), _s.Settings.LowDiskGb, startup, junk));

            Motion.CountTo(ScoreValue, report.Score, 1200);
            ScoreRing.Value = report.Score;
            // Ring colour follows the grade: brand gradient when healthy, amber when fair, red below that.
            ScoreRing.SetResourceReference(RingGauge.StrokeProperty,
                report.Score >= 75 ? "AccentGradient" : report.Score >= 50 ? "WarnGradient" : "Danger");
            ScoreGrade.Text = report.Grade;
            ScoreSummary.Text = report.Issues.Count switch
            {
                0 => "All clear",
                1 => "1 thing would make it better",
                var n => $"{n} things would make it better",
            };
            IssueList.ItemsSource = report.Issues.Select(i => new IssueRow(i, i.Action switch
            {
                HealthAction.FreeMemory => "Free memory",
                HealthAction.Startup => "Review",
                _ => "Clean up",
            }, $"−{i.Penalty}")).ToList();
            NoIssues.Visibility = report.Issues.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"Health refresh failed: {e}");
        }
        finally
        {
            _healthBusy = false;
        }
    }

    private async void Fix_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var issue = (HealthIssue)button.Tag;
        var window = (MainWindow)Window.GetWindow(this)!;
        switch (issue.Action)
        {
            case HealthAction.Startup:
                window.ShowStartup();
                break;
            case HealthAction.CleanUp:
                window.ShowCleanup();
                break;
            case HealthAction.FreeMemory:
                button.IsEnabled = false;
                button.Content = "Freeing…";
                await _s.FreeMemoryAsync(); // never throws; logs what it freed
                await Task.Delay(2500); // let the next memory samples reflect it
                await RefreshHealthAsync();
                break;
        }
    }

    private void UpdateHeadline(double memory)
    {
        var cpuValues = _s.Live.CpuValues;
        var cpuRecent = cpuValues.TakeLast(5).DefaultIfEmpty(0).Average();
        var low = _drives.FirstOrDefault(d => d.IsLow(_s.Settings.LowDiskGb));

        Headline.Text = memory >= _s.Settings.AlertRamPercent ? "Memory is running low."
            : cpuRecent >= 90 ? "Your PC is working hard."
            : low is not null ? $"{low.Title} is almost full."
            : "Your PC is running smoothly.";

        Subline.Inlines.Clear();
        Subline.Inlines.Add("Memory ");
        Subline.Inlines.Add(Strong($"{memory:0}%"));
        Subline.Inlines.Add("  ·  CPU ");
        Subline.Inlines.Add(Strong($"{cpuValues.LastOrDefault():0}%"));
        if (_s.LastFreed is { } freed)
        {
            Subline.Inlines.Add("  ·  Raad freed ");
            Subline.Inlines.Add(Strong(Services.Size(freed.Bytes)));
            Subline.Inlines.Add(" " + Services.Ago(freed.At));
        }
        else if (low is not null)
        {
            Subline.Inlines.Add($"  ·  {Services.Size(low.FreeBytes)} free on {low.Letter}");
        }
    }

    private static Run Strong(string text)
    {
        var run = new Run(text) { FontWeight = FontWeights.SemiBold };
        run.SetResourceReference(TextElement.ForegroundProperty, "Ink");
        return run;
    }

    private static string CpuName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            var name = (key?.GetValue("ProcessorNameString") as string)?.Trim() ?? "Processor";
            // "AMD Ryzen 5 7500F 6-Core Processor" → "AMD Ryzen 5 7500F"
            foreach (var noise in new[] { " with Radeon Graphics", " Processor", "(R)", "(TM)", " CPU" })
                name = name.Replace(noise, "", StringComparison.OrdinalIgnoreCase);
            var at = name.IndexOf(" @", StringComparison.Ordinal);
            if (at > 0) name = name[..at];
            var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => !w.EndsWith("-Core", StringComparison.OrdinalIgnoreCase));
            return string.Join(' ', words);
        }
        catch (Exception)
        {
            return "Processor";
        }
    }

    private async void CloseApp_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var name = (string)button.Tag;
        button.IsEnabled = false;
        _s.CloseApp(name, confirmEnd: () => MessageBox.Show(Window.GetWindow(this)!,
            $"{name} has no open window, so it can't be asked to close.\n\nEnd it now? Any unsaved work in {name} will be lost.",
            "End app?", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes);
        await Task.Delay(1500); // give it a moment to exit before re-measuring
        _tick = 0;
        await TickAsync();
    }
}
