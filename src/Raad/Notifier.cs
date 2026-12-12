using System;
using System.Collections.Generic;
using Raad.Core;
using Microsoft.Toolkit.Uwp.Notifications;

namespace Raad;

/// <summary>Windows toast notifications. Clicks come back through ToastNotificationManagerCompat.OnActivated.</summary>
internal static class Notifier
{
    public const string ActionKey = "action";
    public const string AppKey = "app";
    public const string Open = "open";
    public const string Close = "close";

    public static void RamAlert(double usedPercent, IReadOnlyList<AppUsage> top)
    {
        var toast = new ToastContentBuilder()
            .AddArgument(ActionKey, Open)
            .AddText($"Memory is at {usedPercent:0}%")
            .AddText("These apps are using the most. Close one to speed things up.");

        foreach (var app in top)
        {
            toast.AddButton(new ToastButton()
                .SetContent($"Close {app.Name} ({Services.Size(app.Bytes)})")
                .AddArgument(ActionKey, Close)
                .AddArgument(AppKey, app.Name));
        }
        // Old "Close" buttons must not linger in Action Center and act on a different situation later.
        toast.Show(t => t.ExpirationTime = DateTimeOffset.Now.AddMinutes(10));
    }

    public static void Info(string title, string text) =>
        new ToastContentBuilder().AddArgument(ActionKey, Open).AddText(title).AddText(text).Show();
}
