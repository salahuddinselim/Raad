using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Raad.Core;

namespace Raad;

public partial class ActivityPage : UserControl, IPage
{
    private Services _s = null!;

    public ActivityPage() => InitializeComponent();

    void IPage.Init(Services services)
    {
        _s = services;
        LogList.ItemsSource = _s.Log.Entries; // live: new entries appear at the top
    }

    void IPage.OnShown() { }

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(AppPaths.LogFile)) return;
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(AppPaths.LogFile) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _s.Log.Add($"Could not open the log: {ex.Message}");
        }
    }
}

/// <summary>Splits an activity line ("Dec 7 14:03  message") into its time or its text.</summary>
public sealed class LogPartConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var line = value as string ?? "";
        var split = line.IndexOf("  ", StringComparison.Ordinal);
        if (split < 0) return (string)parameter == "time" ? "" : line;
        return (string)parameter == "time" ? line[..split] : line[(split + 2)..];
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
