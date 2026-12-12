using System;
using System.Windows;
using System.Windows.Media;

namespace Raad;

/// <summary>
/// A rounded bar that grows to <see cref="Value"/> (0–100). It fills from empty the first time it is shown
/// and glides to each new value after that. The fill gets a soft highlight along its top edge.
/// </summary>
public sealed class AnimatedBar : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(AnimatedBar),
        new PropertyMetadata(0.0, (d, _) => ((AnimatedBar)d).Glide()));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(AnimatedBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(AnimatedBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The width actually drawn, 0–100. Animated towards <see cref="Value"/>.</summary>
    private static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(AnimatedBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    public static readonly DependencyProperty DelayMsProperty = DependencyProperty.Register(nameof(DelayMs), typeof(double), typeof(AnimatedBar),
        new PropertyMetadata(0.0));

    /// <summary>Wait this long before filling, so bars in a list ripple in one after another.</summary>
    public double DelayMs { get => (double)GetValue(DelayMsProperty); set => SetValue(DelayMsProperty, value); }

    private bool _loaded;

    public AnimatedBar()
    {
        Height = 8;
        SnapsToDevicePixels = true;
        Loaded += (_, _) =>
        {
            _loaded = true;
            Replay();
        };
        Unloaded += (_, _) => _loaded = false;
    }

    /// <summary>Fill again from empty, e.g. when the page is opened.</summary>
    public void Replay()
    {
        BeginAnimation(ShownProperty, null);
        SetValue(ShownProperty, 0.0);
        Motion.To(this, ShownProperty, Clamp(Value), 900, Motion.Out, DelayMs);
    }

    private static double Clamp(double v) => double.IsNaN(v) ? 0 : Math.Clamp(v, 0, 100);

    private void Glide()
    {
        if (_loaded) Motion.To(this, ShownProperty, Clamp(Value), 700);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var r = h / 2;
        dc.DrawRoundedRectangle(Track ?? Brushes.Transparent, null, new Rect(0, 0, w, h), r, r);

        var shown = (double)GetValue(ShownProperty);
        var fw = w * shown / 100;
        if (fw < 0.5 || Fill is null) return;
        fw = Math.Max(fw, h); // never thinner than a dot, so small values still show a rounded cap
        var fill = new Rect(0, 0, Math.Min(fw, w), h);
        dc.DrawRoundedRectangle(Fill, null, fill, r, r);
        // Highlight: a faint white sheen on the top half.
        dc.DrawRoundedRectangle(Sheen, null, new Rect(fill.X + 1, 1, Math.Max(0, fill.Width - 2), h / 2 - 0.5), r / 2, r / 2);
    }

    private static readonly Brush Sheen = Frozen(new LinearGradientBrush(Color.FromArgb(0x38, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90));

    private static Brush Frozen(Brush b)
    {
        b.Freeze();
        return b;
    }
}
