using Microsoft.Win32;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace Raad.Core;

public sealed record StoreApp(string FullName, string FamilyName, string Name, string DisplayName, string? Publisher)
{
    /// <summary>The friendly name from the safe-to-remove list, or null if the app is not on it.</summary>
    public string? BloatName => BloatCatalog.Match(Name);
}

/// <summary>
/// Apps that come preinstalled with Windows or a new PC and that most people never open.
/// Removing them only affects the current account, and each can be reinstalled from the Microsoft Store.
/// Deliberately excludes anything Windows itself depends on (Store, Photos, Calculator, Xbox services, codecs, ...).
/// </summary>
public static class BloatCatalog
{
    private static readonly (string Prefix, string Name)[] Entries =
    [
        ("Microsoft.BingNews", "Microsoft News"),
        ("Microsoft.BingWeather", "Weather"),
        ("Microsoft.BingSearch", "Bing Search"),
        ("Microsoft.GetHelp", "Get Help"),
        ("Microsoft.Getstarted", "Tips"),
        ("Microsoft.MicrosoftSolitaireCollection", "Solitaire Collection"),
        ("Microsoft.People", "People"),
        ("Microsoft.WindowsFeedbackHub", "Feedback Hub"),
        ("Microsoft.ZuneVideo", "Movies & TV"),
        ("Microsoft.MicrosoftOfficeHub", "Microsoft 365 (Office) app"),
        ("Microsoft.549981C3F5F10", "Cortana"),
        ("Microsoft.WindowsMaps", "Maps"),
        ("Microsoft.Todos", "Microsoft To Do"),
        ("Microsoft.PowerAutomateDesktop", "Power Automate"),
        ("Microsoft.MixedReality.Portal", "Mixed Reality Portal"),
        ("Microsoft.Microsoft3DViewer", "3D Viewer"),
        ("Microsoft.SkypeApp", "Skype"),
        ("Microsoft.Windows.DevHome", "Dev Home"),
        ("MicrosoftTeams", "Microsoft Teams (personal)"),
        ("Clipchamp.Clipchamp", "Clipchamp"),
        ("SpotifyAB.SpotifyMusic", "Spotify"),
        ("Disney.37853FA22FAF4", "Disney+"),
        ("4DF9E0F8.Netflix", "Netflix"),
        ("AmazonVideo.PrimeVideo", "Prime Video"),
        ("BytedancePte.Ltd.TikTok", "TikTok"),
        ("Facebook.", "Facebook / Instagram"),
        ("king.com.", "King games (Candy Crush, ...)"),
        ("5A894077.McAfeeSecurity", "McAfee (trial)"),
    ];

    public static string? Match(string packageName)
    {
        foreach (var (prefix, name) in Entries)
            if (packageName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return name;
        return null;
    }
}

/// <summary>Store (packaged) apps installed for the current user. No admin rights are needed for any of this.</summary>
public sealed class StoreApps
{
    private readonly PackageManager _manager = new();

    public IReadOnlyList<StoreApp> List()
    {
        var list = new List<StoreApp>();
        foreach (var p in _manager.FindPackagesForUser(""))
        {
            try
            {
                if (p.IsFramework || p.IsResourcePackage || p.SignatureKind != PackageSignatureKind.Store) continue;
                string display;
                try { display = p.DisplayName; } catch { display = ""; }
                if (string.IsNullOrWhiteSpace(display) || display.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
                    display = p.Id.Name;
                string? publisher;
                try { publisher = p.PublisherDisplayName; } catch { publisher = null; }
                list.Add(new StoreApp(p.Id.FullName, p.Id.FamilyName, p.Id.Name, display, publisher));
            }
            catch (Exception) { /* a broken package must not hide the rest */ }
        }
        return list
            .GroupBy(a => a.FamilyName, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .OrderBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Removes the app for the current user only. Throws with Windows' reason if it fails.</summary>
    public async Task RemoveAsync(StoreApp app)
    {
        var result = await _manager.RemovePackageAsync(app.FullName).AsTask();
        if (result.ExtendedErrorCode is { } error && error.HResult != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.ErrorText) ? error.Message : result.ErrorText);
    }
}

/// <summary>
/// Per-app "Let this app run in the background" for Store apps, the same switch as
/// Settings → Apps → (app) → Advanced options. Stored under BackgroundAccessApplications.
/// </summary>
public sealed class BackgroundApps
{
    private const string Path = @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications\";
    private readonly RegistryKey _hive;
    private readonly string _prefix;

    public BackgroundApps() : this(Registry.CurrentUser, "") { }

    public BackgroundApps(RegistryKey hive, string prefix)
    {
        _hive = hive;
        _prefix = prefix;
    }

    public bool IsAllowed(string familyName)
    {
        using var key = _hive.OpenSubKey(_prefix + Path + familyName);
        if (key is null) return true;
        return !(key.GetValue("Disabled") is 1 || key.GetValue("DisabledByUser") is 1);
    }

    public void SetAllowed(string familyName, bool allowed)
    {
        using var key = _hive.CreateSubKey(_prefix + Path + familyName);
        key.SetValue("Disabled", allowed ? 0 : 1, RegistryValueKind.DWord);
        key.SetValue("DisabledByUser", allowed ? 0 : 1, RegistryValueKind.DWord);
    }
}
