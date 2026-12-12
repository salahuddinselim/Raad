using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows;
using Raad.Core;
using Microsoft.Toolkit.Uwp.Notifications;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Raad;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstance;
    private Forms.NotifyIcon? _tray;
    private Services _services = null!;
    private Monitor _monitor = null!;
    private MainWindow? _window;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, @"Local\Raad.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            Shutdown();
            return;
        }

        try
        {
            _services = CreateServices();
            Theme.Apply(_services.Settings.Theme);
            SystemEvents.UserPreferenceChanged += (_, args) =>
            {
                // Windows light/dark switch: follow it when the theme is "Windows default".
                if (args.Category == UserPreferenceCategory.General && _services.Settings.Theme == "System")
                    Dispatcher.BeginInvoke(() => Theme.Apply("System"));
            };
            _monitor = new Monitor(_services);
            _tray = CreateTray();
            _monitor.RamChecked += percent => _tray.Text = $"Raad: memory {percent:0}% used";

            ToastNotificationManagerCompat.OnActivated += toast =>
                Dispatcher.BeginInvoke(() => OnToastClicked(ToastArguments.Parse(toast.Argument)));

            if (!e.Args.Contains("--background")) ShowDashboard();
            await _monitor.StartAsync();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Raad could not start:\n\n{ex.Message}", "Raad",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Quit();
        }
    }

    private static Services CreateServices()
    {
        // Raad was called Boost before 3.0: bring Boost's data folder and startup entry across before anything reads them.
        var renamed = false;
        try
        {
            var legacyDir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LegacyMigration.OldName);
            renamed = LegacyMigration.MoveData(legacyDir, AppPaths.DataDir);
            LegacyMigration.RemoveOldStartupEntry();
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            // A locked file: Raad starts fresh and the old folder stays where it is, untouched.
            System.Diagnostics.Debug.WriteLine($"Could not move Boost's data: {e.Message}");
        }

        var log = new ActivityLog(AppPaths.LogFile);
        var startup = new StartupManager();
        var settings = Settings.Load(AppPaths.SettingsFile);

        if (settings is null)
        {
            // First run: whatever is already off at startup stays off from now on.
            settings = new Settings { BlockedStartup = startup.List().Where(x => !x.Enabled).Select(x => x.Name).ToList() };
            log.Add($"Raad installed. Keeping {settings.BlockedStartup.Count} startup apps switched off");
        }

        else if (renamed)
        {
            LegacyMigration.RenameInSettings(settings);
            log.Add($"Boost is now Raad (from Boost {settings.LastRunVersion ?? "1.0"} to Raad {Services.Version}). " +
                    "Your settings, activity log, memory history and startup choices came along");
            Notifier.Info("Boost is now Raad", "Same app, new name: Raad (رَعْد) means thunder. Your settings and history came along. " +
                "Also new: a lightning-bolt logo, a livelier dashboard and hibernation control in Clean up.");
        }
        else if (settings.RecordRun(Services.Version) is not { } previous)
        {
            // Same version as last time: nothing to say.
        }
        else if (!Settings.IsUpgrade(previous, Services.Version))
        {
            // An older Raad was installed over a newer one: note it, but it isn't news worth a notification.
            log.Add($"Switched from Raad {previous} back to {Services.Version}. Your settings and startup choices were kept");
        }
        else
        {
            // Installed over an older Raad: settings, history and startup choices are kept as they are.
            log.Add($"Updated from Raad {previous} to {Services.Version}. Your settings and startup choices were kept");
            Notifier.Info($"Raad was updated to {Services.Version}", previous.StartsWith("1.")
                ? "New dashboard with live charts, a health score, more places to clean, a large file finder and preinstalled app removal."
                : "New lightning-bolt logo, a livelier animated dashboard, and hibernation control in Clean up.");
        }
        settings.LastRunVersion = Services.Version;

        var history = MetricHistory.Load(AppPaths.HistoryFile, DateTime.Now);
        var services = new Services { Settings = settings, Log = log, History = history };
        services.SaveSettings();
        services.Startup.SetRunAtLogin(settings.StartWithWindows, Environment.ProcessPath!);
        return services;
    }

    private Forms.NotifyIcon CreateTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Raad", null, (_, _) => ShowDashboard());
        menu.Items.Add("Clean temp files now", null, async (_, _) => await _services.CleanTempAsync());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => Quit());

        var tray = new Forms.NotifyIcon { Icon = LoadIcon(), Text = "Raad", Visible = true, ContextMenuStrip = menu };
        tray.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left) ShowDashboard();
        };
        return tray;
    }

    private void OnToastClicked(ToastArguments args)
    {
        if (args.TryGetValue(Notifier.ActionKey, out var action) && action == Notifier.Close
            && args.TryGetValue(Notifier.AppKey, out var app))
        {
            // From a notification Raad only asks windows to close; ending a windowless app needs the dashboard.
            _services.CloseApp(app, confirmEnd: () =>
            {
                _services.Log.Add($"{app} has no window to close. Use Close in this window to end it.");
                ShowDashboard();
                return false;
            });
            return;
        }
        ShowDashboard();
    }

    private void ShowDashboard()
    {
        _window ??= new MainWindow(_services);
        _window.ShowDashboard();
    }

    private void Quit()
    {
        _services?.SaveHistory();
        _window?.AllowClose();
        _window?.Close();
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Icon?.Dispose();
            _tray.Dispose();
        }
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    /// <summary>The Raad logo (streak bolt tile), at the tray's small-icon size.</summary>
    private static Icon LoadIcon()
    {
        using var stream = typeof(App).Assembly.GetManifestResourceStream("raad.ico")!;
        return new Icon(stream, Forms.SystemInformation.SmallIconSize);
    }
}
