using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Raad;

/// <summary>
/// Every animation in Raad goes through here. All of it is off when Windows' "Animation effects"
/// (Settings → Accessibility → Visual effects) is off: values then simply jump to where they end.
/// </summary>
internal static class Motion
{
    public static bool Enabled => SystemParameters.ClientAreaAnimation;

    public static readonly IEasingFunction Out = Freeze(new CubicEase { EasingMode = EasingMode.EaseOut });
    public static readonly IEasingFunction Spring = Freeze(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 });

    private static IEasingFunction Freeze(EasingFunctionBase e)
    {
        e.Freeze();
        return e;
    }

    public static Duration Ms(double ms) => new(TimeSpan.FromMilliseconds(ms));

    /// <summary>Animates <paramref name="property"/> to <paramref name="to"/>, continuing from wherever it is now.</summary>
    public static void To(IAnimatable target, DependencyProperty property, double to, double ms = 600,
        IEasingFunction? ease = null, double delayMs = 0)
    {
        if (!Enabled)
        {
            target.BeginAnimation(property, null);
            ((DependencyObject)target).SetValue(property, to);
            return;
        }
        var animation = new DoubleAnimation(to, Ms(ms))
        {
            EasingFunction = ease ?? Out,
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
        };
        target.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
    }

    /// <summary>Fades and lifts an element into place: pages, panels and rows as they appear.</summary>
    public static void Enter(UIElement element, double delayMs = 0, double rise = 14)
    {
        if (!Enabled)
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;
            return;
        }
        var shift = element.RenderTransform as TranslateTransform;
        if (shift is null || shift.IsFrozen) element.RenderTransform = shift = new TranslateTransform();

        element.Opacity = 0;
        shift.Y = rise;
        var begin = TimeSpan.FromMilliseconds(delayMs);
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Ms(380)) { BeginTime = begin, EasingFunction = Out });
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(rise, 0, Ms(520)) { BeginTime = begin, EasingFunction = Out });
    }

    /// <summary>Plays <see cref="Enter"/> on each child of <paramref name="panel"/>, one after another.</summary>
    public static void Stagger(Panel panel, double stepMs = 60, double startMs = 0)
    {
        var delay = startMs;
        foreach (UIElement child in panel.Children)
        {
            if (child.Visibility != Visibility.Visible) continue;
            Enter(child, delay);
            delay += stepMs;
        }
    }

    /// <summary>Replays the fill, sweep and draw-in of every bar, ring and chart under <paramref name="root"/>.</summary>
    public static void ReplayAll(DependencyObject root)
    {
        if (!Enabled) return;
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            switch (child)
            {
                case AnimatedBar bar: bar.Replay(); break;
                case RingGauge ring: ring.Replay(); break;
                case LineChart chart: chart.Replay(); break;
                default: ReplayAll(child); break;
            }
        }
    }

    // ---- Counting numbers ----

    /// <summary>The number a counting TextBlock is showing; animate it and the text follows.</summary>
    public static readonly DependencyProperty NumberProperty = DependencyProperty.RegisterAttached(
        "Number", typeof(double), typeof(Motion), new PropertyMetadata(double.NaN, (d, e) =>
        {
            if (d is TextBlock t && e.NewValue is double v && !double.IsNaN(v))
                t.Text = v.ToString(GetFormat(t), CultureInfo.CurrentCulture);
        }));

    public static readonly DependencyProperty FormatProperty = DependencyProperty.RegisterAttached(
        "Format", typeof(string), typeof(Motion), new PropertyMetadata("0"));

    public static string GetFormat(DependencyObject d) => (string)d.GetValue(FormatProperty);
    public static void SetFormat(DependencyObject d, string value) => d.SetValue(FormatProperty, value);

    /// <summary>Counts the number shown in <paramref name="text"/> up or down to <paramref name="value"/>.</summary>
    public static void CountTo(TextBlock text, double value, double ms = 700)
    {
        var current = (double)text.GetValue(NumberProperty);
        if (double.IsNaN(current))
        {
            // First value: count up from zero so the dashboard comes alive when it opens.
            text.SetValue(NumberProperty, 0.0);
        }
        else if (Math.Abs(current - value) < 0.05)
        {
            return;
        }
        To(text, NumberProperty, value, ms);
    }
}
