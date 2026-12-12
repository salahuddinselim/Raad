using System;
using System.Threading.Tasks;
using System.Windows.Threading;
using Raad.Core;

namespace Raad;

/// <summary>The automatic part: checks memory every 15 s, records history, and does the hourly/daily upkeep.</summary>
internal sealed class Monitor
{
    private static readonly TimeSpan TrimInterval = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan HourlyInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan HistoryInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan HistorySaveInterval = TimeSpan.FromMinutes(10);

    private readonly Services _s;
    private readonly LowSpacePolicy _lowSpace = new(TimeSpan.FromDays(1));
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly DispatcherTimer _live = new() { Interval = TimeSpan.FromSeconds(2) };
    private RamAlertPolicy _alertPolicy = null!;
    private DateTime _lastTrim = DateTime.MinValue;
    private DateTime _lastHourly = DateTime.MinValue;
    private DateTime _lastHistory = DateTime.MinValue;
    private DateTime _lastHistorySave = DateTime.Now;
    private bool _busy;

    /// <summary>Latest RAM use, for the tray tooltip.</summary>
    public event Action<double>? RamChecked;

    public Monitor(Services services)
    {
        _s = services;
        BuildAlertPolicy();
        _s.SettingsChanged += BuildAlertPolicy;
        _timer.Tick += async (_, _) => await TickAsync();
        _live.Tick += (_, _) => _s.Live.Sample();
    }

    private void BuildAlertPolicy() =>
        _alertPolicy = new RamAlertPolicy(
            _s.Settings.AlertRamPercent,
            TimeSpan.FromSeconds(_s.Settings.AlertSustainSeconds),
            TimeSpan.FromMinutes(_s.Settings.AlertCooldownMinutes));

    public async Task StartAsync()
    {
        _s.Live.Sample();
        _live.Start();
        _timer.Start();
        if (DateTime.UtcNow - _s.Settings.LastTempCleanUtc >= TimeSpan.FromHours(24))
            await _s.CleanTempAsync(); // never throws; logs its own failure
        await TickAsync();
    }

    private async Task TickAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var now = DateTime.Now;
            var memory = SystemStats.Memory();
            RamChecked?.Invoke(memory.UsedPercent);

            if (now - _lastHistory >= HistoryInterval)
            {
                _lastHistory = now;
                _s.History.Add(now, Math.Round(memory.UsedPercent, 1));
                if (now - _lastHistorySave >= HistorySaveInterval)
                {
                    _lastHistorySave = now;
                    _s.SaveHistory();
                }
            }

            if (memory.UsedPercent >= _s.Settings.TrimRamPercent && now - _lastTrim >= TrimInterval)
            {
                _lastTrim = now;
                var count = await Task.Run(_s.Processes.TrimBackground);
                var after = SystemStats.Memory();
                var freed = (long)after.AvailableBytes - (long)memory.AvailableBytes;
                if (freed >= 1L << 20)
                {
                    _s.LastFreed = (freed, now);
                    _s.Log.Add($"RAM was {memory.UsedPercent:0}%: freed {Services.Size(freed)} from {count} background apps");
                }
            }

            if (_alertPolicy.ShouldAlert(memory.UsedPercent, now))
            {
                var top = ProcessGrouper.Top(await Task.Run(_s.Processes.Snapshot), _s.Settings.NeverClose, 3);
                Notifier.RamAlert(memory.UsedPercent, top);
                _s.Log.Add($"RAM stayed above {_s.Settings.AlertRamPercent}%: sent a notification");
            }

            if (now - _lastHourly >= HourlyInterval)
            {
                _lastHourly = now;
                await HourlyAsync(now);
            }
        }
        catch (Exception e)
        {
            _s.Log.Add($"Check failed: {e.Message}");
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task HourlyAsync(DateTime now)
    {
        // Independent jobs: one failing must not skip the others.
        if (DateTime.UtcNow - _s.Settings.LastTempCleanUtc >= TimeSpan.FromHours(24))
            await _s.CleanTempAsync();

        try
        {
            foreach (var name in _s.Startup.Enforce(_s.Settings.BlockedStartup))
                _s.Log.Add($"{name} turned itself back on at startup: turned it off again");
        }
        catch (Exception e)
        {
            _s.Log.Add($"Startup check failed: {e.Message}");
        }

        try
        {
            foreach (var drive in await Task.Run(Drives.List))
            {
                if (!_lowSpace.ShouldAlert(drive, _s.Settings.LowDiskGb, now)) continue;
                Notifier.Info($"{drive.Title} is almost full",
                    $"Only {Services.Size(drive.FreeBytes)} free. Open Raad → Clean up to make room.");
                _s.Log.Add($"Low disk space: {Services.Size(drive.FreeBytes)} free on {drive.Title}");
            }
        }
        catch (Exception e)
        {
            _s.Log.Add($"Disk check failed: {e.Message}");
        }
    }
}
