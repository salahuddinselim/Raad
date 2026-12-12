using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Raad.Core;

namespace Raad;

public partial class CleanupPage : UserControl, IPage
{
    private sealed record ProgramRow(InstalledProgram Program, string Size);
    private sealed record JunkRow(JunkLocation Location, string Name, string Detail, string Size, bool Blocked, bool CanClean)
    {
        /// <summary>Size as a share of the biggest location's, 0–100, for the bar under the name.</summary>
        public double Share { get; init; }
        public double Delay { get; init; }
    }

    private Services _s = null!;
    private IReadOnlyList<ProgramRow> _programs = [];
    private bool _loading;

    public CleanupPage() => InitializeComponent();

    void IPage.Init(Services services) => _s = services;

    async void IPage.OnShown() => await LoadAsync();

    private Window Owner => Window.GetWindow(this)!;

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            BuildScopes();
            var junkTask = _s.MeasureJunkAsync();
            var binTask = Task.Run(RecycleBin.Query);
            var appsTask = Task.Run(_s.StoreApps.List);
            var programsTask = Task.Run(_s.Programs.List);
            var hibernationTask = Task.Run(Hibernation.Query);

            await ShowJunk(junkTask);
            await ShowBin(binTask);
            await ShowHibernation(hibernationTask);
            await ShowApps(appsTask);
            await ShowPrograms(programsTask);
        }
        finally
        {
            _loading = false;
        }
    }

    private async Task ShowJunk(Task<IReadOnlyList<(JunkLocation Location, long Bytes)>> measure)
    {
        try
        {
            var found = await measure;
            var biggest = Math.Max(1, found.Count > 0 ? found.Max(f => f.Bytes) : 1);
            var rows = found.Select((f, i) => ToRow(f.Location, f.Bytes) with
            {
                Share = 100.0 * f.Bytes / biggest,
                Delay = 120 + i * 70,
            }).ToList();
            JunkList.ItemsSource = rows;
            // Only what Clean all would free now; caches of open browsers say so on their own rows.
            var now = found.Zip(rows).Where(p => p.Second.CanClean).Sum(p => p.First.Bytes);
            var waiting = found.Zip(rows).Where(p => p.Second.Blocked).Sum(p => p.First.Bytes);
            var last = _s.Settings.LastTempCleanUtc == default ? "" : $"  ·  temp files cleaned automatically {Services.Ago(_s.Settings.LastTempCleanUtc.ToLocalTime())}";
            JunkSummary.Text = (now < 1L << 20 ? "Nothing to clean right now" : $"{Services.Size(now)} can be freed now")
                + (waiting >= 1L << 20 ? $", {Services.Size(waiting)} more once browsers are closed" : "") + last;
            CleanAllButton.IsEnabled = rows.Any(r => r.CanClean);
        }
        catch (Exception e)
        {
            JunkSummary.Text = $"Could not measure: {e.Message}";
        }
    }

    private JunkRow ToRow(JunkLocation location, long bytes)
    {
        var blocked = location.BlockedBy is { } p && JunkCatalog.IsRunning(p);
        var detail = blocked ? $"Close {location.BlockedByName} to clean it"
            : location.Id == JunkCatalog.TempId ? $"Files apps left behind more than {_s.Settings.TempMinAgeHours} hours ago"
            : location.Description;
        var size = bytes < 1L << 20 ? "–" : Services.Size(bytes);
        return new JunkRow(location, location.Name, detail, size, blocked, CanClean: !blocked && bytes >= 1L << 20);
    }

    private async Task CleanAsync(IReadOnlyList<JunkLocation> locations)
    {
        CleanAllButton.IsEnabled = false;
        JunkList.IsEnabled = false;
        JunkSummary.Text = "Cleaning…";
        long freed = 0;
        foreach (var location in locations)
            freed += await _s.CleanJunkAsync(location); // never throws; logs its own result
        JunkList.IsEnabled = true;
        await ShowJunk(_s.MeasureJunkAsync());
        JunkSummary.Text = $"Freed {Services.Size(freed)}.  " + JunkSummary.Text;
    }

    private async void CleanAll_Click(object sender, RoutedEventArgs e)
    {
        var rows = (JunkList.ItemsSource as IEnumerable<JunkRow> ?? []).Where(r => r.CanClean).Select(r => r.Location).ToList();
        await CleanAsync(rows);
    }

    private async void CleanOne_Click(object sender, RoutedEventArgs e) =>
        await CleanAsync([(JunkLocation)((Button)sender).Tag]);

    // ---- Large files ----

    private const long LargeMinBytes = 100L << 20;
    private const int LargeMax = 30;

    private sealed record LargeRow(LargeFile File, string Detail, string Size);

    private CancellationTokenSource? _scan;

    private void BuildScopes()
    {
        var selected = (ScopePanel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string);
        ScopePanel.Children.Clear();
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        AddScope("Your folders", profile);
        foreach (var d in Drives.List()) AddScope(d.Letter, d.Root);
        var match = ScopePanel.Children.OfType<RadioButton>().FirstOrDefault(r => (string)r.Tag == selected)
            ?? (RadioButton)ScopePanel.Children[0];
        match.IsChecked = true;

        void AddScope(string label, string path) =>
            ScopePanel.Children.Add(new RadioButton
            {
                Content = label, Tag = path, GroupName = "LargeScope",
                Style = (Style)FindResource("Segment"), ToolTip = path,
            });
    }

    private string SelectedScope =>
        (string)ScopePanel.Children.OfType<RadioButton>().First(r => r.IsChecked == true).Tag;

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (_scan is not null)
        {
            _scan.Cancel(); // the button says "Stop" while scanning
            return;
        }

        var root = SelectedScope;
        _scan = new CancellationTokenSource();
        ScanButton.Content = "Stop";
        LargePanel.Visibility = Visibility.Visible;
        LargeList.ItemsSource = null;
        LargeStatusRow.Visibility = Visibility.Visible;
        _lastDeleted = null;
        UndoButton.Visibility = Visibility.Collapsed;
        LargeStatus.Text = $"Looking through {root}… This can take a minute on a big drive.";
        try
        {
            var token = _scan.Token;
            var files = await Task.Run(() => LargeFileFinder.Find(root, LargeMinBytes, LargeMax, token), token);
            ShowLarge(files, root);
        }
        catch (OperationCanceledException)
        {
            LargeStatus.Text = "Stopped.";
        }
        catch (Exception ex)
        {
            LargeStatus.Text = $"Could not look through {root}: {ex.Message}";
        }
        finally
        {
            _scan.Dispose();
            _scan = null;
            ScanButton.Content = "Find large files";
        }
    }

    /// <summary>The file the last Delete moved to the Recycle Bin, so a mis-click can be undone right here.</summary>
    private LargeFile? _lastDeleted;

    private void ShowLarge(IReadOnlyList<LargeFile> files, string root, string? note = null)
    {
        var rows = files.OrderByDescending(f => f.Bytes).Select(f => new LargeRow(f,
            $"{f.Folder}  ·  {f.LastWriteUtc.ToLocalTime():d MMM yyyy}", Services.Size(f.Bytes))).ToList();
        LargeList.ItemsSource = rows;
        LargeStatusRow.Visibility = rows.Count == 0 || note is not null ? Visibility.Visible : Visibility.Collapsed;
        LargeStatus.Text = note ?? $"No files of {Services.Size(LargeMinBytes)} or more in {root}.";
        UndoButton.Visibility = note is not null && _lastDeleted is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    private IReadOnlyList<LargeFile> ListedFiles =>
        (LargeList.ItemsSource as IEnumerable<LargeRow> ?? []).Select(r => r.File).ToList();

    private async void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_lastDeleted is not { } file) return;
        UndoButton.IsEnabled = false;
        try
        {
            if (RecycleBin.Restore(file.Path)) // shell call: stays on the UI thread
            {
                _s.Log.Add($"Restored {file.Path} from the Recycle Bin");
                _lastDeleted = null;
                ShowLarge([.. ListedFiles, file], SelectedScope, $"Restored {file.Name} to {file.Folder}.");
            }
            else
            {
                _lastDeleted = null;
                ShowLarge(ListedFiles, SelectedScope, $"{file.Name} is no longer in the Recycle Bin, so it can't be restored.");
            }
        }
        catch (Exception ex)
        {
            _s.Log.Add($"Could not restore {file.Path}: {ex.Message}");
            LargeStatus.Text = $"Could not restore {file.Name}: {ex.Message}  Open the Recycle Bin and choose Restore.";
        }
        finally
        {
            UndoButton.IsEnabled = true;
        }
        await ShowBin(Task.Run(RecycleBin.Query));
    }

    private void ShowFile_Click(object sender, RoutedEventArgs e)
    {
        var file = (LargeFile)((Button)sender).Tag;
        try
        {
            Process.Start("explorer.exe", $"/select,\"{file.Path}\"")?.Dispose();
        }
        catch (Exception ex)
        {
            MessageBox.Show(Owner, $"Could not open the folder.\n\n{ex.Message}", "Raad", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private async void DeleteFile_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var file = (LargeFile)button.Tag;
        var hasBin = new DriveInfo(Path.GetPathRoot(file.Path)!).DriveType == DriveType.Fixed;
        var message = hasBin
            ? $"Move {file.Name} ({Services.Size(file.Bytes)}) to the Recycle Bin?\n\n{file.Folder}\n\nYou can restore it from the Recycle Bin until you empty it."
            : $"Permanently delete {file.Name} ({Services.Size(file.Bytes)})?\n\n{file.Folder}\n\nThis drive has no Recycle Bin, so this can't be undone.";
        if (MessageBox.Show(Owner, message, "Delete file?", MessageBoxButton.YesNo,
                hasBin ? MessageBoxImage.Question : MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        button.IsEnabled = false;
        try
        {
            // On the UI thread: the shell may show its own dialog (e.g. a file too big for the Recycle Bin).
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file.Path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                hasBin ? Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin : Microsoft.VisualBasic.FileIO.RecycleOption.DeletePermanently);
            _s.Log.Add(hasBin
                ? $"Moved {file.Path} to the Recycle Bin ({Services.Size(file.Bytes)})"
                : $"Deleted {file.Path} ({Services.Size(file.Bytes)})");
            var remaining = ListedFiles.Where(f => f != file).ToList();
            _lastDeleted = hasBin ? file : null;
            ShowLarge(remaining, SelectedScope, hasBin
                ? $"Moved {file.Name} ({Services.Size(file.Bytes)}) to the Recycle Bin."
                : $"Deleted {file.Name} ({Services.Size(file.Bytes)}).");
            await ShowBin(Task.Run(RecycleBin.Query));
        }
        catch (Exception ex)
        {
            button.IsEnabled = true;
            _s.Log.Add($"Could not delete {file.Path}: {ex.Message}");
            MessageBox.Show(Owner, $"{file.Name} could not be deleted. It may be open in another app.\n\n{ex.Message}", "Raad",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private async Task ShowBin(Task<RecycleBinInfo> query)
    {
        try
        {
            var bin = await query;
            BinDetail.Text = bin.Items == 0 ? "Empty" : $"{bin.Items:N0} {(bin.Items == 1 ? "item" : "items")}  ·  {Services.Size(bin.Bytes)}";
            BinButton.IsEnabled = bin.Items > 0;
        }
        catch (Exception e)
        {
            BinDetail.Text = $"Could not read the Recycle Bin: {e.Message}";
        }
    }

    // ---- Hibernation ----

    private HibernationStatus? _hibernation;

    private HibernationMode? SelectedHibernationMode =>
        HibernationModes.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag is string tag
            ? Enum.Parse<HibernationMode>(tag) : null;

    private async Task ShowHibernation(Task<HibernationStatus> query)
    {
        try
        {
            var h = _hibernation = await query;
            var file = h.Mode == HibernationMode.Off ? "No hibernation file"
                : h.FileBytes > 0 ? $"Using {Services.Size(h.FileBytes)} on {Services.SystemDrive.Name.TrimEnd('\\')}"
                : "File size unknown";
            HibernationDetail.Text = $"Now: {Hibernation.Name(h.Mode)}  ·  {file}  ·  Fast Startup {(h.FastStartup ? "on" : "off")}";
            HibernationAdvice.Text = AdviceFor(h);
            foreach (var r in HibernationModes.Children.OfType<RadioButton>())
                r.IsChecked = (string)r.Tag == h.Mode.ToString();
            HibernationModes.IsEnabled = true;
            UpdateHibernationApply();
        }
        catch (Exception e)
        {
            _hibernation = null;
            HibernationDetail.Text = $"Could not read the hibernation settings: {e.Message}";
            HibernationAdvice.Text = "";
            HibernationModes.IsEnabled = false;
            HibernationApply.IsEnabled = false;
        }
    }

    private static string AdviceFor(HibernationStatus h)
    {
        var pc = h.HasBattery ? "laptop" : "desktop";
        if (h.IsRecommended)
            return h.HasBattery
                ? "Recommended for a laptop: Hibernate saves your work if the battery runs out."
                : "Recommended for a desktop: no space is spent on a file you don't need.";
        return h.Recommended == HibernationMode.Off
            ? $"This looks like a {pc}. Turning it off frees about {Services.Size(Math.Max(h.FileBytes, h.EstimatedBytes(h.Mode)))}."
            : $"This looks like a {pc}. Full keeps Hibernate, so your work is saved if the battery runs out.";
    }

    private void UpdateHibernationApply() =>
        HibernationApply.IsEnabled = _hibernation is { } h && SelectedHibernationMode is { } m && m != h.Mode;

    private void HibernationMode_Checked(object sender, RoutedEventArgs e)
    {
        if (HibernationApply is not null) UpdateHibernationApply(); // also fires while the XAML loads
    }

    private async void HibernationApply_Click(object sender, RoutedEventArgs e)
    {
        if (_hibernation is not { } h || SelectedHibernationMode is not { } mode || mode == h.Mode) return;

        var change = Hibernation.Describe(h, mode);
        if (MessageBox.Show(Owner,
                $"You are about to switch hibernation from \"{Hibernation.Name(h.Mode)}\" to \"{Hibernation.Name(mode)}\".\n\n"
                + change.ToMessage()
                + "\n\nThis changes a Windows setting for everyone on this PC, and Windows will ask for permission. "
                + "Continue at your own risk?",
                "Before you change hibernation", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        HibernationApply.IsEnabled = false;
        HibernationModes.IsEnabled = false;
        HibernationDetail.Text = "Applying…";
        try
        {
            await Hibernation.ApplyAsync(mode);
            var after = await Task.Run(Hibernation.Query);
            var freed = h.FileBytes - after.FileBytes;
            _s.Log.Add($"Set hibernation from {Hibernation.Name(h.Mode)} to {Hibernation.Name(mode)}"
                + (freed >= 1L << 20 ? $": freed {Services.Size(freed)}" : "")
                + $". To undo, choose \"{Hibernation.Name(h.Mode)}\" here, or run as admin: {change.UndoCommand}");
            await ShowHibernation(Task.FromResult(after));
            HibernationAdvice.Text = $"Done. To undo: choose \"{Hibernation.Name(h.Mode)}\" and click Apply, "
                + $"or run this in Terminal (Admin): {change.UndoCommand}";
        }
        catch (OperationCanceledException)
        {
            await ShowHibernation(Task.Run(Hibernation.Query));
            HibernationAdvice.Text = "Nothing changed: Windows' permission prompt was declined.";
        }
        catch (Exception ex)
        {
            _s.Log.Add($"Could not change hibernation: {ex.Message}");
            await ShowHibernation(Task.Run(Hibernation.Query));
            HibernationAdvice.Text = $"Nothing changed: {ex.Message}";
        }
    }

    private async Task ShowApps(Task<IReadOnlyList<StoreApp>> list)
    {
        try
        {
            var bloat = (await list).Where(a => a.BloatName is not null).ToList();
            BloatList.ItemsSource = bloat;
            BloatEmpty.Visibility = bloat.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception e)
        {
            BloatList.ItemsSource = null;
            BloatEmptyText.Text = $"Could not list apps: {e.Message}";
            BloatEmpty.Visibility = Visibility.Visible;
        }
    }

    private async Task ShowPrograms(Task<IReadOnlyList<InstalledProgram>> list)
    {
        try
        {
            _programs = (await list)
                .Select(p => new ProgramRow(p, p.SizeBytes > 0 ? Services.Size(p.SizeBytes) : ""))
                .ToList();
        }
        catch (Exception e)
        {
            _programs = [];
            ProgramCount.Text = $"Could not list programs: {e.Message}";
            return;
        }
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var query = Search.Text.Trim();
        var rows = query.Length == 0 ? _programs
            : _programs.Where(r => r.Program.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || (r.Program.Publisher?.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false)).ToList();
        ProgramList.ItemsSource = rows;
        ProgramCount.Text = $"{rows.Count} of {_programs.Count} programs";
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ApplyFilter();
    }

    private async void EmptyBin_Click(object sender, RoutedEventArgs e)
    {
        var bin = RecycleBin.Query();
        if (MessageBox.Show(Owner,
                $"Permanently delete {bin.Items:N0} items ({Services.Size(bin.Bytes)}) in the Recycle Bin?\n\nThis can't be undone.",
                "Empty Recycle Bin?", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        BinButton.IsEnabled = false;
        BinDetail.Text = "Emptying…";
        try
        {
            await Task.Run(RecycleBin.Empty);
            _s.Log.Add($"Emptied the Recycle Bin: freed {Services.Size(bin.Bytes)}");
        }
        catch (Exception ex)
        {
            _s.Log.Add($"Could not empty the Recycle Bin: {ex.Message}");
        }
        await ShowBin(Task.Run(RecycleBin.Query));
    }

    private async void RemoveApp_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var app = (StoreApp)button.Tag;
        if (MessageBox.Show(Owner,
                $"Remove {app.DisplayName}?\n\nIt is removed for your account only. You can reinstall it from the Microsoft Store at any time.",
                "Remove app?", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        button.IsEnabled = false;
        button.Content = "Removing…";
        try
        {
            await _s.StoreApps.RemoveAsync(app);
            _s.Log.Add($"Removed {app.DisplayName} (reinstall it from the Microsoft Store if you need it)");
        }
        catch (Exception ex)
        {
            _s.Log.Add($"Could not remove {app.DisplayName}: {ex.Message}");
            MessageBox.Show(Owner, $"Windows could not remove {app.DisplayName}.\n\n{ex.Message}", "Raad",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        await ShowApps(Task.Run(_s.StoreApps.List));
    }

    private void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        var program = (InstalledProgram)((Button)sender).Tag;
        var permission = program.ForAllUsers ? " Windows may ask for permission because it is installed for everyone on this PC." : "";
        if (MessageBox.Show(Owner,
                $"Uninstall {program.Name}?\n\nRaad will open {program.Name}'s own uninstaller. Follow its steps to finish.{permission}",
                "Uninstall program?", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        try
        {
            InstalledPrograms.StartUninstaller(program);
            _s.Log.Add($"Opened the uninstaller for {program.Name}");
        }
        catch (Exception ex)
        {
            _s.Log.Add($"Could not start the uninstaller for {program.Name}: {ex.Message}");
            MessageBox.Show(Owner, $"The uninstaller for {program.Name} could not be started.\n\n{ex.Message}\n\nTry Settings → Apps → Installed apps.",
                "Raad", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        // The list refreshes when the window is activated again after the uninstaller closes.
    }
}
