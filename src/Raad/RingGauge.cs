using System;
using System.Windows;
using System.Windows.Media;

namespace Raad;

/// <summary>
/// The health score ring: a track circle and an arc that sweeps to <see cref="Value"/> out of 100,
/// with a glowing cap at its end. Put the number inside it with a Grid.
/// </summary>
public sealed class RingGauge : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(RingGauge),
        new PropertyMetadata(double.NaN, (d, _) => ((RingGauge)d).Sweep()));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(RingGauge),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(RingGauge),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(RingGauge),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public double Thickness { get; set; } = 10;

    private void Sweep()
    {
        if (double.IsNaN(Value)) return;
        Motion.To(this, ShownProperty, Math.Clamp(Value, 0, 100), 1200, Motion.Out);
    }

    /// <summary>Sweeps again from empty, e.g. when the page is opened.</summary>
    public void Replay()
    {
        if (double.IsNaN(Value) || !Motion.Enabled) return;
        BeginAnimation(ShownProperty, null);
        SetValue(ShownProperty, 0.0);
        Sweep();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= Thickness * 2) return;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = (size - Thickness) / 2;

        if (Track is not null) dc.DrawEllipse(null, new Pen(Track, Thickness), center, radius, radius);

        var shown = (double)GetValue(ShownProperty);
        if (shown <= 0.2 || Stroke is null) return;

        // Clockwise from 12 o'clock.
        var angle = Math.Min(shown, 99.99) / 100 * 2 * Math.PI;
        var start = new Point(center.X, center.Y - radius);
        var end = new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
        var arc = new StreamGeometry();
        using (var g = arc.Open())
        {
            g.BeginFigure(start, false, false);
            g.ArcTo(end, new Size(radius, radius), 0, angle > Math.PI, SweepDirection.Clockwise, true, false);
        }
        arc.Freeze();
        var pen = new Pen(Stroke, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawGeometry(null, pen, arc);

        // A soft glow and a bright dot at the tip.
        var glow = new RadialGradientBrush(Color.FromArgb(0x70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
        dc.DrawEllipse(glow, null, end, Thickness * 1.3, Thickness * 1.3);
        dc.DrawEllipse(Brushes.White, null, end, Thickness * 0.22, Thickness * 0.22);
    }
}
