using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Raad;

/// <summary>
/// Light and dark palettes from docs/DESIGN.md. Brushes live in Application.Resources and every view uses
/// DynamicResource, so switching theme repaints the open window in place.
/// </summary>
internal static class Theme
{
    private static readonly Dictionary<string, (string Dark, string Light)> Palette = new()
    {
        ["Canvas"] = ("#0F1113", "#EEF0F2"),
        ["Content"] = ("#15181B", "#F8F9FA"),
        ["Surface1"] = ("#1A1D20", "#FFFFFF"),
        ["Surface2"] = ("#23272B", "#F0F2F4"),
        ["Hairline"] = ("#2C3135", "#E2E5E8"),
        ["HairlineStrong"] = ("#3A4046", "#CDD2D6"),
        ["Ink"] = ("#E8EAEC", "#1B1F23"),
        ["InkMuted"] = ("#9BA3AB", "#5F6872"),
        ["Accent"] = ("#3FAE8E", "#2E8F73"),
        ["Spark"] = ("#8EDF86", "#4DBF6A"),     // the lime end of the brand gradient
        ["Gold"] = ("#FFD75E", "#D9A21F"),      // the logo's speed streaks; highlights only
        ["AccentHover"] = ("#4CC09F", "#277D64"),
        ["OnAccent"] = ("#FFFFFF", "#FFFFFF"),
        ["Cpu"] = ("#7A9CC6", "#4F78AD"),
        ["Warn"] = ("#D4A13A", "#B07F17"),
        ["Danger"] = ("#E06C6C", "#C24141"),
    };

    public static bool IsDark { get; private set; } = true;

    public static event Action? Changed;

    /// <param name="mode">"System", "Light" or "Dark".</param>
    public static void Apply(string mode)
    {
        IsDark = mode switch
        {
            "Dark" => true,
            "Light" => false,
            _ => SystemIsDark(),
        };

        var resources = Application.Current.Resources;
        foreach (var (key, (dark, light)) in Palette)
        {
            var color = (Color)ColorConverter.ConvertFromString(IsDark ? dark : light);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources[key] = brush;
        }

        // Brand gradients (logo tile, primary button, chart lines, bars): spruce to lime, left to right.
        resources["AccentGradient"] = Gradient(Get("Accent"), Get("Spark"));
        resources["WarnGradient"] = Gradient(Get("Warn"), Get("Gold"));
        var wash = new LinearGradientBrush(Blend(Get("Surface1"), Get("Accent"), IsDark ? 0.13 : 0.09), Get("Surface1"), new Point(0, 0), new Point(0.7, 1));
        wash.Freeze();
        resources["HeroWash"] = wash;
        resources["CpuGradient"] = Gradient(Get("Cpu"), Blend(Get("Cpu"), Colors.White, 0.35));
        Changed?.Invoke();
    }

    private static LinearGradientBrush Gradient(Color from, Color to)
    {
        var brush = new LinearGradientBrush(from, to, new Point(0, 0.5), new Point(1, 0.5));
        brush.Freeze();
        return brush;
    }

    public static Color Blend(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static Color Get(string key) => ((SolidColorBrush)Application.Current.Resources[key]).Color;

    private static bool SystemIsDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is 0;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_CAPTION_COLOR = 35;

    /// <summary>Dark or light title bar to match, tinted with the window colour on Windows 11 (ignored on 10).</summary>
    public static void ApplyTitleBar(Window window)
    {
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        var dark = IsDark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        var c = Get("Canvas");
        var colorRef = c.R | (c.G << 8) | (c.B << 16);
        DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref colorRef, sizeof(int));
    }
}
