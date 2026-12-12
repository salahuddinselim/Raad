using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Raad.Core;

namespace Raad;

public partial class SettingsPage : UserControl, IPage
{
    private Services _s = null!;
    private bool _loading;

    public SettingsPage() => InitializeComponent();

    void IPage.Init(Services services)
    {
        _s = services;
        VersionText.Text = $"Raad {Services.Version}";
        Load();
    }

    void IPage.OnShown() { }

    private void Load()
    {
        _loading = true;
        var s = _s.Settings;
        (s.Theme switch { "Light" => ThemeLight, "Dark" => ThemeDark, _ => ThemeSystem }).IsChecked = true;
        RunAtLogin.IsChecked = s.StartWithWindows;
        TrimBox.Text = s.TrimRamPercent.ToString();
        AlertBox.Text = s.AlertRamPercent.ToString();
        SustainBox.Text = s.AlertSustainSeconds.ToString();
        DiskBox.Text = s.LowDiskGb.ToString();
        TempBox.Text = s.TempMinAgeHours.ToString();
        NeverCloseBox.Text = string.Join(", ", s.NeverClose);
        SaveStatus.Text = "";
        _loading = false;
    }

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || _s is null) return;
        _s.Settings.Theme = sender == ThemeLight ? "Light" : sender == ThemeDark ? "Dark" : "System";
        Theme.Apply(_s.Settings.Theme);
        _s.SaveSettings();
    }

    private void RunAtLogin_Click(object sender, RoutedEventArgs e)
    {
        _s.Settings.StartWithWindows = RunAtLogin.IsChecked == true;
        _s.SaveSettings();
        try
        {
            _s.Startup.SetRunAtLogin(_s.Settings.StartWithWindows, Environment.ProcessPath!);
            _s.Log.Add(_s.Settings.StartWithWindows ? "Raad will start when you sign in" : "Raad will no longer start when you sign in");
        }
        catch (Exception ex)
        {
            _s.Log.Add($"Could not change Raad's own startup: {ex.Message}");
        }
    }

    private static int? Read(TextBox box, int min, int max) =>
        int.TryParse(box.Text.Trim(), out var v) && v >= min && v <= max ? v : null;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var trim = Read(TrimBox, 50, 95);
        var alert = Read(AlertBox, 50, 99);
        var sustain = Read(SustainBox, 15, 3600);
        var disk = Read(DiskBox, 1, 1000);
        var temp = Read(TempBox, 1, 720);

        string? problem =
            trim is null ? "Free memory: enter a number from 50 to 95." :
            alert is null ? "Memory warning: enter a number from 50 to 99." :
            sustain is null ? "Warning delay: enter 15 to 3600 seconds." :
            disk is null ? "Drive warning: enter 1 to 1000 GB." :
            temp is null ? "Temporary files: enter 1 to 720 hours." : null;
        if (problem is not null)
        {
            SaveStatus.Text = problem;
            SaveStatus.SetResourceReference(TextBlock.ForegroundProperty, "Warn");
            return;
        }

        var s = _s.Settings;
        s.TrimRamPercent = trim!.Value;
        s.AlertRamPercent = alert!.Value;
        s.AlertSustainSeconds = sustain!.Value;
        s.LowDiskGb = disk!.Value;
        s.TempMinAgeHours = temp!.Value;
        s.NeverClose = NeverCloseBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        _s.ApplySettings();
        _s.Log.Add("Settings changed");

        Load();
        SaveStatus.Text = "Saved.";
        SaveStatus.SetResourceReference(TextBlock.ForegroundProperty, "InkMuted");
    }

    private void Undo_Click(object sender, RoutedEventArgs e) => Load();

    private void OpenData_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            using var _ = Process.Start(new ProcessStartInfo(AppPaths.DataDir) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _s.Log.Add($"Could not open the data folder: {ex.Message}");
        }
    }
}
