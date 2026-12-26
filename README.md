<p align="center"><img src="design/logo/ico/256.png" width="96" alt="Raad logo"></p>

<h1 align="center">Raad <sub>رَعْد</sub></h1>

<p align="center">A Windows 11 app that keeps your PC fast on its own, quietly, from the system tray.<br>Version 3.0.0 · formerly <b>Boost</b></p>

**Raad** (رَعْد) is Arabic for *thunder*: the sound that follows the lightning bolt in the logo. Until version 3.0 the app was called Boost.

## Watch the film

<p align="center"><a href="https://cdn.jsdelivr.net/gh/salahuddinselim/Raad@main/video/raad-film/out/raad-film-web.mp4"><img src="video/raad-film/out/raad-video-cover.jpg" width="900" alt="Play the Raad launch film (0:37)"></a></p>

Click the play button to watch the 37-second film in your browser — Raad takes a PC from a health score of 57 to 100, freeing memory, cleaning caches, turning off hibernation and unwanted startup apps. [Play the MP4 directly](https://cdn.jsdelivr.net/gh/salahuddinselim/Raad@main/video/raad-film/out/raad-film-web.mp4) ([file in this repo](video/raad-film/out/raad-film-web.mp4), 720p).

---

## What's new in 3.0

- **Boost is now Raad.** Same app, new name. Installing 3.0 over Boost upgrades it in place: your settings, activity log, memory history and startup choices come along, Boost's old folder and shortcuts are removed, and "Boost" in Settings → Apps becomes "Raad". See [Upgrading from Boost](#upgrading-from-boost).
- **A new lightning-bolt logo.** A white bolt leaning forward with gold speed streaks trailing behind it, on a spruce-to-lime tile: Raad makes your PC blazing fast, and the logo is already moving. It's in the taskbar, tray, Start menu and installer; in the sidebar the bolt strikes in when the window opens and the streaks whoosh every few seconds.
- **A livelier dashboard.** The health score is a ring that sweeps to your score, numbers count up, the memory and CPU charts glide along with a pulsing dot on the newest reading (and say "Collecting…" right after Raad starts), the 24-hour chart draws itself in, and pages slide in when you switch. Each app in "Using the most memory" and each cache on Clean up gets a bar showing its size, and drive bars fill in when the page opens. Everything stays still if you've turned off **Animation effects** in Windows (Settings → Accessibility → Visual effects).
- **Hibernation** on the Clean up page: see how much space the hidden hibernation file (hiberfil.sys) takes and switch it **Off**, to **Fast Startup only** (a smaller file) or **Full**. Raad recommends Off for desktops and Full for laptops, which need Hibernate when the battery runs out. Windows asks for permission once, and every change is written to Activity. It never makes your PC run slower: the file only affects starting up after a full shut down.

## What's new in 2.1

- **Health score** on the Overview page: one number out of 100 and what's costing points (memory, nearly full drives, too many startup apps, junk files), each with a button that fixes it or takes you to the fix.
- **More places to clean**: browser caches (Edge, Chrome, Brave, Vivaldi, Firefox), crash reports and graphics shader caches, next to temp files. One **Clean all**, or clean each one. A browser's cache is only cleaned while that browser is closed, and sign-ins, history and passwords are never touched.
- **Large files**: find the 30 biggest files in your folders or on any drive. **Show** opens the folder; **Delete** moves the file to the Recycle Bin, and **Undo** puts it straight back. Windows, programs, app data and hidden folders are never listed.

## What's new in 2.0

- **A full dashboard** with a sidebar: Overview, Clean up, Startup & background, Activity and Settings.
- **Live charts** for memory and CPU (last 5 minutes) and a **24-hour memory history** that survives restarts.
- **Every drive** gets a space bar and a low-space warning, not just C:.
- **Remove preinstalled apps** (News, Solitaire, Clipchamp, Candy Crush, Disney+, …) from a curated safe list. Each one can be reinstalled from the Microsoft Store.
- **Uninstall any program** from one list. Raad opens the program's own uninstaller.
- **Empty the Recycle Bin** and see how much space temp files are taking.
- **Background app switches** for Store apps.
- **Light and dark theme** that follows Windows (or pick one yourself).

Upgrading from 1.0 or 2.0 keeps everything: your settings, activity log, memory history and the startup apps you switched off. See [Upgrading](#upgrading-from-10-or-20).

## Releases

The current release is **v3.0.0** (`dist\RaadSetup-3.0.0.exe`). Versions follow semantic versioning (`MAJOR.MINOR.PATCH`) and every release is tagged in Git as `v<version>`, for example `v3.0.0`. See [CHANGELOG.md](CHANGELOG.md) for the full history.

| Version | Name | Highlights |
|---|---|---|
| **3.0.0** | Raad | Renamed from Boost, new logo, animated dashboard, hibernation control |
| 2.1.0 | Boost | Health score, more cache locations, large-file finder |
| 2.0.0 | Boost | Dashboard, live charts, preinstalled apps, uninstaller, themes |
| 1.0.0 | Boost | First release |

To publish a release: bump the version in the three places listed under [Build from source](#build-from-source), run `.\build.ps1`, commit, tag with `git tag v<version>`, and push with `git push --follow-tags`.

## What it does on its own

| Automatically | How often | Safe because |
|---|---|---|
| Frees memory from background apps when RAM passes **80%** | at most every 10 minutes | It only trims working sets (Windows pages them back in when needed). Nothing is closed and no work is lost. The app you're using is skipped. |
| Warns you when RAM stays above **85% for 2 minutes** | at most every 30 minutes | It's just a notification with "Close" buttons for the biggest apps. You decide. |
| Cleans your temp folder | once a day | Only files older than 24 hours. Never follows folder links, and refuses to touch drive roots, your user folder, Documents, Desktop or Windows. Browser caches, crash reports and shader caches are only cleaned when you click **Clean** or **Clean all**. |
| Keeps startup apps you switched off **switched off** | every hour | It uses the same on/off switch as Task Manager, so you can change anything back there. |
| Warns when **any drive** is nearly full | every hour, once a day per drive | Notification only. "Nearly full" is under 20 GB free, or under 10% free on small drives such as USB sticks. |
| Records memory use | once a minute | Feeds the 24-hour chart. Kept in a small text file in your data folder. |

## The dashboard

Click the tray icon to open it.

| Page | What's there |
|---|---|
| **Overview** | A one-line status ("Your PC is running smoothly."), the health score with fixes, live memory and CPU charts, the 24-hour memory chart with its busiest moment, the apps using the most memory (each with **Close**) and every drive's free space. |
| **Clean up** | Temporary files and caches (**Clean all**, or one at a time), the Recycle Bin (**Empty**), the hibernation file (**Off**, **Fast Startup only** or **Full**, with a recommendation for desktops and laptops), the 30 biggest files of 100 MB or more in your folders or on a drive (**Show**, **Delete** to the Recycle Bin, then **Undo**), preinstalled apps you can **Remove**, and every installed program with **Uninstall** and a search box. |
| **Startup & background** | Switches for apps that start with Windows, and for Store apps allowed to run in the background. |
| **Activity** | Everything Raad did, newest first. |
| **Settings** | Theme, start with Windows, the memory, drive and temp-file thresholds, and apps Raad should never offer to close. |

Closing the window only hides it. Raad keeps running in the tray.

### The health score

The score starts at 100 and loses points for each issue below. The Overview page lists the issues worst first, each with a button: **Free memory** frees it now, **Clean up** and **Review** open the page that fixes it. 90 and up is Excellent, 75 Good, 50 Fair, below that Needs attention.

| Issue | Points lost |
|---|---|
| Memory above 75% (average over the last minute) | up to 30, reached at 95% |
| A nearly full drive | 25 for the Windows drive, 10 for any other; 35 at most in total |
| More than 8 apps start with Windows | 2 for each one over 8, 15 at most |
| Temporary files and caches Raad can clean right now (an open browser's cache isn't counted) | 5 from 1 GB, 10 from 5 GB |

### Large files

**Your folders** looks through your user folder; a drive letter looks through the whole drive. Windows, Program Files, ProgramData, app data (AppData, and dot-folders such as .vscode), hidden folders and the Recycle Bin are skipped, so only files you put there are listed. **Delete** moves a file to the Recycle Bin, and **Undo** right after puts it back. On a drive without a Recycle Bin, such as most USB sticks, Raad says the delete is permanent before asking.

### What Raad never touches
- Windows services, scheduled tasks, drivers or system files.
- Windows processes (`dwm`, `explorer`, `svchost`, WebView2, audio and graphics drivers, …). These are never offered for closing.
- Anything Windows depends on. The preinstalled-app list leaves out the Store, Photos, Calculator, Xbox services, codecs and similar.
- Browser cookies, history, passwords and sign-ins. Only the cache folders are cleaned, and only while that browser is closed.
- Nothing is removed without asking. Every Remove, Uninstall, Delete and Empty asks first, and "Close" on an app with no window asks before ending it.

Raad itself never needs administrator rights. When you uninstall a program that was installed for everyone on the PC, that program's own uninstaller may ask for permission.

## Install

1. Run **`dist\RaadSetup-3.0.0.exe`**.
2. Click through. There's no admin prompt, because it installs just for your account to `%LOCALAPPDATA%\Programs\Raad`.
3. Leave **"Start Raad when I sign in"** ticked so it can do its job in the background.

Raad then appears in the system tray (click `^` next to the clock if it's hidden). It needs **Windows 10 1809 or newer** (built for Windows 11). Nothing else is required, because .NET is bundled.

> Windows SmartScreen may say "Windows protected your PC" because the installer isn't code-signed. Click **More info → Run anyway**.

### Upgrading from Boost

Raad is Boost with a new name. Just run `RaadSetup-3.0.0.exe`; you don't need to uninstall Boost first.

- The installer closes Boost, installs Raad to `%LOCALAPPDATA%\Programs\Raad`, and removes Boost's old program folder and its Start menu and desktop shortcuts. Settings → Apps lists **Raad** where Boost used to be.
- On its first start, Raad moves Boost's data folder (`%LOCALAPPDATA%\Boost`: settings, activity log, memory history) to `%LOCALAPPDATA%\Raad`, replaces Boost's "start when I sign in" entry with its own, and swaps "Boost" for "Raad" in *Never offer to close*. It never overwrites data Raad already has.
- It then shows a "Boost is now Raad" notification and writes it in Activity. The startup apps you switched off stay off.
- Any Boost version works, from 1.0 on. Coming from 1.0, the 24-hour chart starts empty and fills in over the first day.

## Uninstall

Either of these works:
- **Settings → Apps → Installed apps → Raad → Uninstall**
- **Start menu → right-click Raad → Uninstall**

The uninstaller stops Raad and removes the program, its shortcuts, its sign-in entry and its data folder (`%LOCALAPPDATA%\Raad`: settings, log and memory history). Your own choices stay as they are, because they are Windows settings, not Raad's:
- Startup apps you switched off **stay off**. Turn them back on in Task Manager → Startup apps.
- Background switches stay as you set them. Change them in Settings → Apps → (app) → Advanced options.
- Removed preinstalled apps stay removed. Reinstall them from the Microsoft Store.

## Settings

Change them on the **Settings** page. They are saved to `%LOCALAPPDATA%\Raad\settings.json`. If you edit that file by hand, quit Raad first.

| Setting | Default | Meaning |
|---|---|---|
| `Theme` | System | `System` (follow Windows), `Light` or `Dark` |
| `TrimRamPercent` | 80 | RAM % at which background memory is freed |
| `AlertRamPercent` | 85 | RAM % that triggers a warning… |
| `AlertSustainSeconds` | 120 | …if it stays that high this long |
| `AlertCooldownMinutes` | 30 | Minimum time between warnings |
| `LowDiskGb` | 20 | Free-space warning threshold for every drive (10% on small drives) |
| `TempMinAgeHours` | 24 | Only temp files (and graphics shader cache files) older than this are deleted |
| `StartWithWindows` | true | Start at sign-in |
| `NeverClose` | explorer, Raad, claude, Code, devenv | Apps never offered for closing |
| `LastRunVersion` | (set by Raad) | Used to detect upgrades |

Data folder: `%LOCALAPPDATA%\Raad` holds `settings.json`, `activity.log` and `memory-history.csv`.

## Build from source

Requirements: the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`).

```powershell
.\build.ps1          # runs the tests, publishes a self-contained exe, builds dist\RaadSetup-3.0.0.exe
# After installing: click through every page of the installed app and check it (29 checks, screenshots in out\).
# It closes any running Raad first, and only opens the hibernation confirmation to answer No: nothing is changed.
powershell -File tests\e2e\ui-test.ps1 -Exe "$env:LOCALAPPDATA\Programs\Raad\Raad.exe" -OutDir out
```

Or step by step:

```powershell
dotnet test Raad.sln                    # 83 unit tests
dotnet run --project src\Raad           # run the app from source
```

To release a new version, change `<Version>` in `src/Raad/Raad.csproj`, `AppVersion` in `installer/Raad.iss` and the fallback version in `src/Raad/Services.cs`. Keep the installer's `AppId` unchanged so the new version upgrades in place.

## Project layout

```
Raad/
├── src/
│   ├── Raad.Core/          Logic with no UI (unit-tested, apart from direct Windows calls such as the Recycle Bin):
│   │                        memory/CPU stats, 24 h history, drives and low-space policy, process grouping,
│   │                        temp cleaner, junk locations (browser caches, crash reports, shader caches),
│   │                        large file finder, health score, Recycle Bin (empty, restore), startup manager, installed programs,
│   │                        Store apps + preinstalled-app catalog + background switches, settings, activity log
│   └── Raad/               WPF tray app
│       ├── App.xaml(.cs)    Tray icon, startup, upgrade detection, theme following Windows
│       ├── Monitor.cs       The automatic part (timers)
│       ├── MainWindow       Sidebar shell
│       ├── *Page.xaml       Overview, Clean up, Startup & background, Activity, Settings
│       ├── LineChart.cs     The chart control
│       ├── Theme.cs         Light/dark palettes and title bar colour
│       └── Styles.xaml      Buttons, switches, rows, panels, scrollbars
├── tests/Raad.Tests/       xUnit tests (registry tests use a throwaway key, never your real settings)
├── installer/Raad.iss      Inno Setup script (per-user install, in-place upgrade, uninstaller)
├── design/logo/             Logo source SVGs and rendered sizes
├── docs/DESIGN.md           The design system (colours, type, components), based on Linear's DESIGN.md
├── docs/design.md           Original 1.0 design notes
├── video/raad-film/         Source and renders of the launch film (out/raad-film-web.mp4)
├── build.ps1                One-command build
└── dist/                    Built installers
```

## The design

The 2.0 look follows `docs/DESIGN.md`, adapted from Linear's design system in [awesome-design-md](https://github.com/VoltAgent/awesome-design-md). Panels are set apart by background shade and 1px hairlines, with no shadows. There is one accent colour, used sparingly. Process and package names use a monospace font. The UI font is Segoe UI, so the app sits naturally next to Windows Settings.

## The logo

The mark is a **streak bolt**: a white lightning bolt leaning forward, with three gold speed streaks trailing behind it, on a tile that runs from deep spruce to lime. One idea: Raad makes your PC blazing fast, and the bolt is already on the move. At 16–24 px it becomes a single bold upright bolt so it still reads in the tray.

| File | What |
|---|---|
| `src/Raad/Logo.xaml` | The artwork the app draws (sharp at any size, and animated in the sidebar) |
| `design/logo/raad-bolt.svg` | Full-colour master |
| `design/logo/raad-bolt-small.svg` | The 16–24 px cut |
| `design/logo/raad-bolt-mono.svg` | One-colour master (no tile) for print, stamps and single-colour use |
| `design/logo/bolt/` | The three concepts it was chosen from |

After changing `Logo.xaml`, run `powershell -File design\logo\render.ps1` to re-render the PNGs and `raad.ico`.
