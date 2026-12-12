param([string]$Exe, [string]$OutDir)
# End-to-end test of the installed Raad: walks every page with UI Automation, checks real data shows up,
# and screenshots each step. The hibernation check opens the confirmation and answers No: nothing changes.
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $OutDir | Out-Null
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class U {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
}
"@
[U]::SetProcessDPIAware() | Out-Null
$AE = [Windows.Automation.AutomationElement]
$TS = [Windows.Automation.TreeScope]
$results = [Collections.Generic.List[object]]::new()
function Check($name, [bool]$ok, $detail) { $results.Add([pscustomobject]@{ Test = $name; Result = $(if ($ok) { 'PASS' } else { 'FAIL' }); Detail = $detail }) }

function Snap($hwnd, $file) {
  $r = New-Object U+RECT; [U]::GetWindowRect($hwnd, [ref]$r) | Out-Null
  $bmp = New-Object Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T); $g = [Drawing.Graphics]::FromImage($bmp)
  $dc = $g.GetHdc(); [U]::PrintWindow($hwnd, $dc, 2) | Out-Null; $g.ReleaseHdc($dc)
  $bmp.Save((Join-Path $OutDir $file)); $g.Dispose(); $bmp.Dispose()
}
function ById($root, $id) { $root.FindFirst($TS::Descendants, (New-Object Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id))) }
function ByName($root, $name) { $root.FindFirst($TS::Descendants, (New-Object Windows.Automation.PropertyCondition($AE::NameProperty, $name))) }
function TextOf($el) { if ($el) { $el.Current.Name } else { $null } }
function Click($el) {
  $b = $el.Current.BoundingRectangle
  [U]::SetCursorPos([int]($b.X + $b.Width / 2), [int]($b.Y + $b.Height / 2)) | Out-Null
  [U]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [U]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
}
function Show-InView($el) {
  # Scroll the visible page until the element is inside the window.
  $wr = $win.Current.BoundingRectangle
  $pane = $win.FindAll($TS::Descendants, (New-Object Windows.Automation.PropertyCondition($AE::IsScrollPatternAvailableProperty, $true))) |
    Where-Object { -not $_.Current.IsOffscreen -and $_.Current.BoundingRectangle.Height -gt 200 } | Select-Object -First 1
  $scroll = $pane.GetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern)
  for ($i = 0; $i -lt 40; $i++) {
    $b = $el.Current.BoundingRectangle
    if ($b.Y -gt $wr.Y + 60 -and $b.Bottom -lt $wr.Bottom - 30) { break }
    if ($b.Y -ge $wr.Bottom - 30 -or $b.IsEmpty) { $scroll.Scroll('NoAmount', 'SmallIncrement') } else { $scroll.Scroll('NoAmount', 'SmallDecrement') }
    Start-Sleep -Milliseconds 60
  }
}
function Wait-Until([scriptblock]$cond, [int]$seconds = 20) {
  $end = (Get-Date).AddSeconds($seconds)
  while ((Get-Date) -lt $end) { try { $v = & $cond; if ($v) { return $v } } catch {}; Start-Sleep -Milliseconds 500 }
  return $null
}

# ---- Start ----
Get-Process Raad -EA 0 | Stop-Process -Force; Start-Sleep 1
$proc = Start-Process $Exe -PassThru
$hwnd = Wait-Until { $proc.Refresh(); if ($proc.MainWindowHandle -ne 0) { $proc.MainWindowHandle } } 15
Check 'App starts and opens its window' ([bool]$hwnd) "pid $($proc.Id)"
[U]::ShowWindow($hwnd, 9) | Out-Null; [U]::SetForegroundWindow($hwnd) | Out-Null
$win = $AE::FromHandle($hwnd)
Check 'Window title' ($win.Current.Name -eq 'Raad') $win.Current.Name

# ---- 1. Overview ----
$score = Wait-Until { $a = TextOf (ById $win 'ScoreValue'); Start-Sleep -Milliseconds 1500; $b = TextOf (ById $win 'ScoreValue'); if ($a -match '^\d+$' -and $a -eq $b) { $b } } 30  # wait until it stops counting
Check 'Overview: health score shows a number' ([bool]$score) "score $score, grade '$(TextOf (ById $win 'ScoreGrade'))'"
$mem = Wait-Until { $t = TextOf (ById $win 'MemValue'); if ($t -match '^\d+$') { $t } } 10
Check 'Overview: memory % shows' ([bool]$mem) "$mem% · $(TextOf (ById $win 'MemDetail'))"
$cpu = TextOf (ById $win 'CpuValue'); Check 'Overview: CPU % shows' ($cpu -match '^\d+$') "$cpu% · $(TextOf (ById $win 'CpuDetail'))"
Check 'Overview: headline' ([bool](TextOf (ById $win 'Headline'))) (TextOf (ById $win 'Headline'))
Check 'Overview: 24-hour peak text' ([bool](TextOf (ById $win 'PeakText'))) (TextOf (ById $win 'PeakText'))
$apps = Wait-Until { $l = ById $win 'TopApps'; $n = $l.FindAll($TS::Children, [Windows.Automation.Condition]::TrueCondition).Count; if ($n -gt 0) { $n } } 15
Check 'Overview: top memory apps listed' ($apps -gt 0) "$apps apps"
$drives = (ById $win 'DriveList').FindAll($TS::Children, [Windows.Automation.Condition]::TrueCondition).Count
Check 'Overview: drives listed' ($drives -gt 0) "$drives drives"
Start-Sleep 2; Snap $hwnd '1-overview.png'

# ---- 2. Clean up ----
Click (ById $win 'NavCleanup'); Start-Sleep 1
$junk = Wait-Until { $t = TextOf (ById $win 'JunkSummary'); if ($t -and $t -ne 'Measuring…' -and $t -ne 'Cleaning…') { $t } } 30
Check 'Clean up: temp files and caches measured' ([bool]$junk) $junk
$bin = Wait-Until { $t = TextOf (ById $win 'BinDetail'); if ($t -and $t -ne 'Measuring…') { $t } } 15
Check 'Clean up: Recycle Bin read' ([bool]$bin) $bin
$hib = Wait-Until { $t = TextOf (ById $win 'HibernationDetail'); if ($t -like 'Now:*') { $t } } 15
Check 'Clean up: hibernation status read' ([bool]$hib) "$hib | $(TextOf (ById $win 'HibernationAdvice'))"
$programs = Wait-Until { $t = TextOf (ById $win 'ProgramCount'); if ($t -match '^\d+ of \d+') { $t } } 30
Check 'Clean up: installed programs listed' ([bool]$programs) $programs
Snap $hwnd '2-cleanup.png'

# Search filter
$search = Wait-Until { ById $win 'Search' } 15
$search.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('micro'); Start-Sleep 1
$filtered = TextOf (ById $win 'ProgramCount')
Check 'Clean up: program search filters the list' ($filtered -ne $programs -and $filtered -match '^\d+ of') "'micro' → $filtered"
$search.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue(''); Start-Sleep 1

# Hibernation: choosing another mode enables Apply; Apply shows the disclosure; No changes nothing.
$apply = ById $win 'HibernationApply'
Check 'Hibernation: Apply is off while the current mode is chosen' (-not $apply.Current.IsEnabled) ''
$reduced = ByName $win 'Fast Startup only'
Show-InView $apply; Start-Sleep -Milliseconds 400
$reduced.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 500
Check 'Hibernation: choosing another mode enables Apply' ($apply.Current.IsEnabled) ''
Click $apply
$dc = New-Object Windows.Automation.PropertyCondition($AE::NameProperty, 'Before you change hibernation')
$dialog = Wait-Until { $d = $win.FindFirst($TS::Children, $dc); if (-not $d) { $d = $AE::RootElement.FindFirst($TS::Children, $dc) }; $d } 10
Check 'Hibernation: confirmation appears before any change' ([bool]$dialog) ''
if ($dialog) {
  $text = ($dialog.FindAll($TS::Descendants, [Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name; try { $_.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value } catch {} }) -join "`n"
  foreach ($part in 'WHAT WILL HAPPEN', 'RISKS', 'HOW TO UNDO', 'Terminal (Admin)', 'own risk') {
    Check "Hibernation dialog says '$part'" ($text -like "*$part*") ''
  }
  Snap ([IntPtr]$dialog.Current.NativeWindowHandle) '3-hibernation-confirm.png'
  Click (ByName $dialog 'No'); Start-Sleep 1
}
$after = TextOf (ById $win 'HibernationDetail')
Check 'Hibernation: answering No changes nothing' ($after -eq $hib) $after

# Large files: scan your folders.
$scan = ById $win 'ScanButton'; Show-InView $scan; Start-Sleep -Milliseconds 400; Click $scan
$large = Wait-Until { $n = (ById $win 'LargeList').FindAll($TS::Children, [Windows.Automation.Condition]::TrueCondition).Count; $s = TextOf (ById $win 'LargeStatus'); if ($n -gt 0) { "$n files" } elseif ($s -like 'No files*') { $s } } 120
Check 'Clean up: large file scan finishes' ([bool]$large) $large
Start-Sleep 1; Snap $hwnd '4-large-files.png'

# ---- 3. Startup & background ----
Click (ById $win 'NavStartup'); Start-Sleep 3
$switches = $win.FindAll($TS::Descendants, (New-Object Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [Windows.Automation.ControlType]::CheckBox))).Count
Check 'Startup & background: app switches listed' ($switches -gt 0) "$switches switches"
Snap $hwnd '5-startup.png'

# ---- 4. Activity ----
Click (ById $win 'NavActivity'); Start-Sleep 2
$items = $win.FindAll($TS::Descendants, (New-Object Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [Windows.Automation.ControlType]::Text))) |
  Where-Object { $_.Current.Name -match 'Raad|freed|Clean|Updated|startup' }
Check 'Activity: log entries shown' ($items.Count -gt 0) "$($items.Count) entries, e.g. '$($items[0].Current.Name)'"
Snap $hwnd '6-activity.png'

# ---- 5. Settings ----
Click (ById $win 'NavSettings'); Start-Sleep 2
$radios = $win.FindAll($TS::Descendants, (New-Object Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [Windows.Automation.ControlType]::RadioButton))) | ForEach-Object { $_.Current.Name }
Check 'Settings: theme choices shown' (($radios -join ',') -match 'Light' -and ($radios -join ',') -match 'Dark') ($radios -join ', ')
Snap $hwnd '7-settings.png'

# ---- Back to Overview: entrance plays again ----
Click (ById $win 'NavOverview'); Start-Sleep -Milliseconds 250; Snap $hwnd '8-overview-entrance.png'
Start-Sleep 2; Check 'Overview: still live after switching pages' ((TextOf (ById $win 'MemValue')) -match '^\d+$') ''

# ---- Close hides to tray ----
$win.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep 1
$proc.Refresh()
Check 'Closing the window keeps Raad running in the tray' (-not $proc.HasExited) ''

$results | Format-Table -AutoSize | Out-String -Width 220
"{0} passed, {1} failed" -f ($results | Where-Object Result -eq 'PASS').Count, ($results | Where-Object Result -eq 'FAIL').Count





