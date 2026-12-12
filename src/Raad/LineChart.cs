using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Raad;

/// <summary>
/// A line chart: one glowing line that fades in from the left, a soft fill under it, no gridlines,
/// and an optional "busy" band at the top. Points use X from 0 (left) to 1 (right) and Y from 0 to
/// <see cref="Maximum"/>; a NaN Y breaks the line.
/// Motion: the line draws itself in from the left when shown (<see cref="Replay"/>); with
/// <see cref="ScrollStep"/> set, each new sample slides in from the right instead of jumping; with
/// <see cref="LiveDot"/> the newest point pulses.
/// </summary>
public sealed class LineChart : FrameworkElement
{
    public static readonly DependencyProperty PointsProperty = Register(nameof(Points), typeof(IReadOnlyList<Point>), null, OnPointsChanged);
    public static readonly DependencyProperty StrokeProperty = Register(nameof(Stroke), typeof(Brush), null);
    public static readonly DependencyProperty BandBrushProperty = Register(nameof(BandBrush), typeof(Brush), null);
    public static readonly DependencyProperty BandFromProperty = Register(nameof(BandFrom), typeof(double), double.NaN);
    public static readonly DependencyProperty BandLabelProperty = Register(nameof(BandLabel), typeof(string), "busy");
    public static readonly DependencyProperty MaximumProperty = Register(nameof(Maximum), typeof(double), 100.0);

    private static readonly DependencyProperty RevealProperty = Register("Reveal", typeof(double), 1.0);
    private static readonly DependencyProperty OffsetProperty = Register("Offset", typeof(double), 0.0);
    private static readonly DependencyProperty PulseProperty = Register("Pulse", typeof(double), 0.0);

    private static DependencyProperty Register(string name, Type type, object? defaultValue, PropertyChangedCallback? changed = null) =>
        DependencyProperty.Register(name, type, typeof(LineChart),
            new FrameworkPropertyMetadata(defaultValue, FrameworkPropertyMetadataOptions.AffectsRender, changed));

    public IReadOnlyList<Point>? Points { get => (IReadOnlyList<Point>?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public Brush? BandBrush { get => (Brush?)GetValue(BandBrushProperty); set => SetValue(BandBrushProperty, value); }
    public double BandFrom { get => (double)GetValue(BandFromProperty); set => SetValue(BandFromProperty, value); }
    public string BandLabel { get => (string)GetValue(BandLabelProperty); set => SetValue(BandLabelProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    /// <summary>The X distance between two samples (0–1). New points slide in over <see cref="ScrollMs"/>. 0 = no sliding.</summary>
    public double ScrollStep { get; set; }
    public double ScrollMs { get; set; } = 1900;

    /// <summary>Pulse a halo around the newest point.</summary>
    public bool LiveDot { get; set; }

    /// <summary>Shown at the left while a live chart is still filling up after Raad starts.</summary>
    public string CollectingLabel { get; set; } = "Collecting…";

    public LineChart()
    {
        IsVisibleChanged += (_, _) => UpdatePulse();
        Unloaded += (_, _) =>
        {
            _pulsing = false;
            BeginAnimation(PulseProperty, null);
        };
    }

    /// <summary>Draw the line in again from the left, e.g. when the page is opened.</summary>
    public void Replay()
    {
        if (!Motion.Enabled) return;
        BeginAnimation(RevealProperty, null);
        SetValue(RevealProperty, 0.0);
        Motion.To(this, RevealProperty, 1, 1100, Motion.Out);
    }

    private static void OnPointsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var chart = (LineChart)d;
        if (chart.ScrollStep > 0 && e.OldValue is IReadOnlyList<Point> { Count: > 0 } && Motion.Enabled)
        {
            var slide = new DoubleAnimation(chart.ScrollStep, 0, Motion.Ms(chart.ScrollMs));
            Timeline.SetDesiredFrameRate(slide, 30); // a slow slide: 30 fps is smooth and cheap
            chart.BeginAnimation(OffsetProperty, slide);
        }
        chart.UpdatePulse();
    }

    private bool _pulsing;

    private void UpdatePulse()
    {
        var want = LiveDot && IsVisible && Motion.Enabled && Points is { Count: > 0 };
        if (want == _pulsing) return;
        _pulsing = want;
        if (!want)
        {
            BeginAnimation(PulseProperty, null);
            return;
        }
        var pulse = new DoubleAnimation(0, 1, Motion.Ms(1600)) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Motion.Out };
        Timeline.SetDesiredFrameRate(pulse, 30);
        BeginAnimation(PulseProperty, pulse);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); // hit-testable, keeps layout stable
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        double Y(double v) => h - 2 - Math.Clamp(v / Maximum, 0, 1) * (h - 4);

        if (!double.IsNaN(BandFrom) && BandBrush is SolidColorBrush band)
        {
            var y = Y(BandFrom);
            dc.DrawRectangle(new LinearGradientBrush(WithAlpha(band.Color, 0x26), WithAlpha(band.Color, 0x08), 90), null, new Rect(0, 0, w, y));
            var dash = new Pen(new SolidColorBrush(WithAlpha(band.Color, 0x90)), 1) { DashStyle = new DashStyle([3, 3], 0) };
            dc.DrawLine(dash, new Point(0, y + 0.5), new Point(w, y + 0.5));

            var label = new FormattedText(BandLabel, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 11, band, dpi);
            dc.DrawText(label, new Point(w - label.Width - 2, Math.Max(0, y - label.Height)));
        }

        if (Points is not { Count: > 0 } points || Stroke is not SolidColorBrush stroke) return;
        var color = stroke.Color;
        var offset = (double)GetValue(OffsetProperty);
        var reveal = (double)GetValue(RevealProperty);

        dc.PushClip(new RectangleGeometry(new Rect(-2, -2, w * reveal + 4, h + 4)));

        // Older samples fade out to the left; a wide faint pass under the line makes it glow.
        var lineBrush = new LinearGradientBrush(WithAlpha(color, 0x55), color, 0);
        var glowBrush = new LinearGradientBrush(WithAlpha(color, 0x00), WithAlpha(color, 0x40), 0);
        var fill = new LinearGradientBrush(WithAlpha(color, 0x55), WithAlpha(color, 0x00), 90);
        var pen = new Pen(lineBrush, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var glow = new Pen(glowBrush, 7) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

        var segment = new List<Point>();
        Point? last = null;
        Point? first = null;
        void Flush()
        {
            if (segment.Count == 1)
                dc.DrawEllipse(stroke, null, segment[0], 1.5, 1.5);
            else if (segment.Count > 1)
            {
                var area = new StreamGeometry();
                using (var g = area.Open())
                {
                    g.BeginFigure(new Point(segment[0].X, h), true, true);
                    foreach (var p in segment) g.LineTo(p, false, true);
                    g.LineTo(new Point(segment[^1].X, h), false, false);
                }
                area.Freeze();
                dc.DrawGeometry(fill, null, area);

                var line = new StreamGeometry();
                using (var g = line.Open())
                {
                    g.BeginFigure(segment[0], false, false);
                    for (var i = 1; i < segment.Count; i++) g.LineTo(segment[i], true, true);
                }
                line.Freeze();
                dc.DrawGeometry(null, glow, line);
                dc.DrawGeometry(null, pen, line);
            }
            segment.Clear();
        }

        foreach (var p in points)
        {
            if (double.IsNaN(p.Y)) Flush();
            else
            {
                var pt = new Point((Math.Clamp(p.X, 0, 1) + offset) * (LiveDot ? w - 10 : w), Y(p.Y)); // room for the live dot
                segment.Add(pt);
                first ??= pt;
                last = pt;
            }
        }
        Flush();

        // Still filling up (Raad just started): a dashed guide from the left edge, and say so.
        if (ScrollStep > 0 && first is { } f && f.X > w * 0.06)
        {
            var guide = new Pen(new SolidColorBrush(WithAlpha(color, 0x50)), 1) { DashStyle = new DashStyle([2, 4], 0) };
            dc.DrawLine(guide, new Point(0, f.Y), new Point(f.X - 4, f.Y));
            var text = new FormattedText(CollectingLabel, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 11, new SolidColorBrush(WithAlpha(color, 0xB0)), dpi);
            // Below the guide when there's room (the busy band sits above it), otherwise above.
            var ty = f.Y + 4 + text.Height <= h ? f.Y + 4 : f.Y - text.Height - 4;
            dc.DrawText(text, new Point(2, Math.Clamp(ty, 0, h - text.Height)));
        }

        if (LiveDot && last is { } end && end.X <= w + 1)
        {
            var pulse = (double)GetValue(PulseProperty);
            var halo = 3 + pulse * 9;
            dc.DrawEllipse(new SolidColorBrush(WithAlpha(color, (byte)(0x70 * (1 - pulse)))), null, end, halo, halo);
            dc.DrawEllipse(stroke, new Pen(Brushes.White, 1.5), end, 3.5, 3.5);
        }

        dc.Pop();
    }

    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
}
