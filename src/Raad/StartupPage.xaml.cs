using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Raad.Core;

namespace Raad;

public partial class StartupPage : UserControl, IPage
{
    private sealed record BackgroundRow(StoreApp App, bool Allowed);

    private Services _s = null!;
    private bool _loading;

    public StartupPage() => InitializeComponent();

    void IPage.Init(Services services) => _s = services;

    async void IPage.OnShown()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            RefreshStartup();
            await RefreshBackgroundAsync();
        }
        finally
        {
            _loading = false;
        }
    }

    private void RefreshStartup()
    {
        try
        {
            var entries = _s.Startup.List().OrderBy(e => e.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
            StartupList.ItemsSource = entries;
            StartupEmpty.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception e)
        {
            _s.Log.Add($"Could not read startup apps: {e.Message}");
        }
    }

    private async Task RefreshBackgroundAsync()
    {
        try
        {
            var apps = await Task.Run(_s.StoreApps.List);
            var rows = apps.Select(a => new BackgroundRow(a, _s.Background.IsAllowed(a.FamilyName))).ToList();
            BackgroundList.ItemsSource = rows;
            BackgroundEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception e)
        {
            BackgroundList.ItemsSource = null;
            BackgroundEmptyText.Text = $"Could not list apps: {e.Message}";
            BackgroundEmpty.Visibility = Visibility.Visible;
        }
    }

    private void Startup_Click(object sender, RoutedEventArgs e)
    {
        var box = (CheckBox)sender;
        var entry = (StartupEntry)box.Tag;
        var enable = box.IsChecked == true;

        try
        {
            _s.Startup.SetEnabled(entry, enable);
            _s.Settings.BlockedStartup.RemoveAll(n => n.Equals(entry.Name, StringComparison.OrdinalIgnoreCase));
            if (!enable) _s.Settings.BlockedStartup.Add(entry.Name);
            _s.SaveSettings();
            _s.Log.Add($"{entry.DisplayName} will {(enable ? "now" : "no longer")} start with Windows");
        }
        catch (Exception ex)
        {
            _s.Log.Add($"Could not change {entry.DisplayName}: {ex.Message}");
        }
        RefreshStartup();
    }

    private void Background_Click(object sender, RoutedEventArgs e)
    {
        var box = (CheckBox)sender;
        var app = (StoreApp)box.Tag;
        var allow = box.IsChecked == true;
        try
        {
            _s.Background.SetAllowed(app.FamilyName, allow);
            _s.Log.Add($"{app.DisplayName} {(allow ? "may run" : "will no longer run")} in the background");
        }
        catch (Exception ex)
        {
            box.IsChecked = !allow;
            _s.Log.Add($"Could not change {app.DisplayName}: {ex.Message}");
        }
    }
}
