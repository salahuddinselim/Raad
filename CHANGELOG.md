# Changelog

All notable changes to Raad are recorded here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and versions follow
[Semantic Versioning](https://semver.org/): `MAJOR.MINOR.PATCH`.

## [3.0.0] - 2026-12-12

### Changed
- **Boost is now Raad.** Installing 3.0 over Boost upgrades it in place: settings,
  activity log, memory history and startup choices are migrated, Boost's old folder
  and shortcuts are removed, and "Boost" in Settings → Apps becomes "Raad".
- A new lightning-bolt logo, used in the taskbar, tray, Start menu and installer.
- A livelier dashboard: animated health-score ring, counting numbers, gliding
  memory/CPU charts, a self-drawing 24-hour chart, size bars for apps and caches,
  and page slide-in transitions. All motion respects Windows' "Animation effects"
  setting.

### Added
- **Hibernation** control on the Clean up page: see the size of `hiberfil.sys` and
  switch hibernation **Off**, to **Fast Startup only**, or **Full**. Raad recommends
  Off for desktops and Full for laptops, and every change is written to Activity.

## [2.1.0]

### Added
- **Health score** on the Overview page, with the issues costing points and a
  button that fixes each one.
- **More places to clean**: browser caches (Edge, Chrome, Brave, Vivaldi, Firefox),
  crash reports and graphics shader caches, next to temp files.
- **Large files**: find the 30 biggest files in your folders or on any drive, with
  **Show**, **Delete** (to the Recycle Bin) and **Undo**.

## [2.0.0]

### Added
- A full dashboard with a sidebar: Overview, Clean up, Startup & background,
  Activity and Settings.
- Live memory and CPU charts (last 5 minutes) and a 24-hour memory history that
  survives restarts.
- A space bar and low-space warning for every drive, not just C:.
- Removing preinstalled apps from a curated safe list.
- Uninstalling any program from one list.
- Emptying the Recycle Bin and seeing how much space temp files take.
- Background app switches for Store apps.
- Light and dark themes that follow Windows (or can be picked manually).

## [1.0.0]

### Added
- First release (as **Boost**): automatic memory trimming, RAM and low-disk
  warnings, daily temp-folder cleaning, startup-app management, and a tray icon.
