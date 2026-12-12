using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Raad;

/// <summary>A page that reloads its data when it is shown (or the window comes back to the front).</summary>
internal interface IPage
{
    void Init(Services services);
    void OnShown();
}

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly UIElement[] _pages;
    private bool _allowClose;

    internal MainWindow(Services services)
    {
        InitializeComponent();
        _pages = [Overview, Cleanup, StartupView, Activity, SettingsView];
        foreach (IPage page in _pages) page.Init(services);

        NavOverview.IsChecked = true;

        SourceInitialized += (_, _) => Theme.ApplyTitleBar(this);
        Theme.Changed += () => Theme.ApplyTitleBar(this);

        _refresh.Tick += async (_, _) => await Overview.TickAsync();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) _refresh.Start();
            else _refresh.Stop(); // nothing is measured while the window is hidden
        };
        // Coming back from an uninstaller or Task Manager: show what changed.
        Activated += (_, _) => Current?.OnShown();

        Loaded += (_, _) => AnimateLogo();
        IsVisibleChanged += (_, _) => { if (IsVisible) AnimateLogo(); };
    }

    /// <summary>
    /// The logo comes alive when the window opens: the bolt strikes in with a small bounce and the gold streaks shoot in
    /// behind it, one after another. Then every 7 s the streaks give a quick forward "whoosh". Nothing moves when
    /// Windows animations are off.
    /// </summary>
    private void AnimateLogo()
    {
        if (!Motion.Enabled) return;
        var bolt = (ScaleTransform)Bolt.RenderTransform;
        var strike = new DoubleAnimation(0.4, 1, Motion.Ms(520)) { EasingFunction = Motion.Spring };
        bolt.BeginAnimation(ScaleTransform.ScaleXProperty, strike);
        bolt.BeginAnimation(ScaleTransform.ScaleYProperty, strike);
        Bolt.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.Ms(200)));

        var streaks = new[] { Streak2, Streak1, Streak3 };
        for (var i = 0; i < streaks.Length; i++)
        {
            var streak = streaks[i];
            var shift = (TranslateTransform)streak.RenderTransform;
            var begin = TimeSpan.FromMilliseconds(180 + i * 90);
            var enter = new DoubleAnimation(-70, 0, Motion.Ms(480)) { BeginTime = begin, EasingFunction = Motion.Out };
            streak.Opacity = 0;
            streak.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.Ms(300)) { BeginTime = begin });
            var delay = i * 0.07;
            enter.Completed += (_, _) => shift.BeginAnimation(TranslateTransform.XProperty, Whoosh(delay));
            shift.BeginAnimation(TranslateTransform.XProperty, enter);
        }
    }

    /// <summary>Rest, then dart forward toward the bolt and settle back: one beat every 7 s.</summary>
    private static DoubleAnimationUsingKeyFrames Whoosh(double delaySeconds)
    {
        var every = TimeSpan.FromSeconds(7);
        var whoosh = new DoubleAnimationUsingKeyFrames
        {
            BeginTime = TimeSpan.FromSeconds(4 + delaySeconds),
            Duration = every,
            RepeatBehavior = RepeatBehavior.Forever,
        };
        whoosh.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        whoosh.KeyFrames.Add(new EasingDoubleKeyFrame(-26, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(160)), Motion.Out));
        whoosh.KeyFrames.Add(new EasingDoubleKeyFrame(10, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(360)), Motion.Out));
        whoosh.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(620)), Motion.Out));
        whoosh.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(every)));
        Timeline.SetDesiredFrameRate(whoosh, 30);
        return whoosh;
    }

    private IPage? Current
    {
        get
        {
            foreach (var page in _pages)
                if (page.Visibility == Visibility.Visible) return (IPage)page;
            return null;
        }
    }

    public void ShowDashboard()
    {
        // Opening from the tray: play the entrance. Just bringing an open window forward: don't.
        if (!IsVisible || WindowState == WindowState.Minimized) Dispatcher.BeginInvoke(() => Entrance(Current as UIElement), DispatcherPriority.Loaded);
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        _ = Overview.TickAsync();
    }

    public void AllowClose() => _allowClose = true;

    internal void ShowCleanup() => NavCleanup.IsChecked = true;

    internal void ShowStartup() => NavStartup.IsChecked = true;

    protected override void OnClosing(CancelEventArgs e)
    {
        // The window's X hides it; Raad keeps running in the tray.
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    /// <summary>Animations play when a page is opened, never when the window is merely re-activated.</summary>
    private void Entrance(UIElement? page)
    {
        if (page == Overview) Overview.PlayEntrance();
        else if (page is not null) Motion.Enter(page, rise: 10);
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (_pages is null) return; // fires during InitializeComponent
        UIElement target = sender == NavCleanup ? Cleanup
            : sender == NavStartup ? StartupView
            : sender == NavActivity ? Activity
            : sender == NavSettings ? SettingsView
            : Overview;

        foreach (var page in _pages) page.Visibility = page == target ? Visibility.Visible : Visibility.Collapsed;
        ((IPage)target).OnShown();
        Entrance(target);
        if (target is UserControl control) control.Focus();
    }
}
