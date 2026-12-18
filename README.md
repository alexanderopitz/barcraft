# Barcraft

**Build your own taskbar for Windows 10 / 11.**

Barcraft is a lightweight, fully customizable taskbar replacement. Run it next to the Windows taskbar or let it replace it completely: pick a style, choose the modules you want, arrange them the way you like, and every change shows up live.

[![Latest release](https://img.shields.io/github/v/release/alexanderopitz/barcraft)](https://github.com/alexanderopitz/barcraft/releases/latest)
[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6)

---

## Features

- **Styles & themes:** Bar, Dock, Glass or Minimal, plus color schemes, blur, opacity, rounded corners, fonts and spacing.
- **Modules:** Start, Pinned, Windows, Media, CPU, GPU, VRAM, RAM, Disk, Network, Battery, Clock, Desktop, Spacer and Separator. Show any of them, in any order.
- **Pinned items & groups:** pin programs, files and folders (drag them in from Explorer), make your own groups and reorder everything by dragging.
- **Window list:** click to show or minimize, middle-click to close, with an optional icons-only mode.
- **Media control:** cover art, title and playback controls for Spotify, YouTube Music and other players.
- **System monitors:** CPU, GPU, VRAM, RAM, disk and network, using the same performance counters as Task Manager.
- **Multi-monitor:** primary monitor only, all monitors, or one specific monitor, at the top or bottom of the screen.
- **Supplement or replace:** keep the Windows taskbar or hide it. Auto-hide (Never / Always / Smart) and hide for full-screen apps.
- **Live settings window:** every change shows up at once, and Cancel undoes it.
- **Plain JSON config:** a commented default config documents every setting. Edits by hand are picked up while the bar runs.
- **Automatic updates:** checks GitHub releases and verifies each download with a SHA-256 checksum.
- **Nothing to install:** a single `.exe` built with the C# compiler that ships with Windows.

## Installation

### Download a release

1. Download `Barcraft.exe` from the [latest release](https://github.com/alexanderopitz/barcraft/releases/latest).
2. Put it in a writable folder, for example `C:\Tools\Barcraft`. Don't use `C:\Program Files`, because the updater has to be able to replace the file.
3. Start `Barcraft.exe`. If SmartScreen warns you, click **More info**, then **Run anyway**.

### Build from source

No SDK or Visual Studio is needed. Barcraft is compiled with the .NET Framework 4 compiler (`csc.exe`) that comes with every Windows 10 / 11 installation.

```powershell
git clone https://github.com/alexanderopitz/barcraft.git
cd barcraft
.\build.bat
```

`build.bat` first tries to build with Windows media control (cover art and titles through the Windows media API, Windows 10 1809 or newer). If that fails, it falls back to a simple media mode, which reads the title from the player window and sends media keys.

## Usage

| Where | Action | Result |
|---|---|---|
| Empty spot on the bar | Right-click | Menu with **Settings…**, **Check for updates…**, **Exit Barcraft** |
| Pinned item | Click | Start it, or bring its running window to the front |
| Pinned item | Middle-click | Start a new instance |
| Pinned item | Drag | Reorder it, or drop it onto a group |
| Window button | Click | Show or minimize |
| Window button | Middle-click | Close |
| Window button | Right-click | Menu, including **Pin to bar** |
| Media module | Click cover or title | Bring the player to the front |
| System monitor | Click | Open Task Manager |
| Explorer | Drag a file or folder onto the bar | Pin it |

### Settings

Right-click the bar and choose **Settings…**:

- **Quick start:** style, color scheme, monitor, position, supplement or replace mode, auto-hide, full-screen behavior and autostart
- **Modules:** what is shown and in which order
- **Pinned:** programs, groups and folders
- **Look:** icons-only window list, compact or airy spacing
- **All settings:** every detail (height, width, corners, opacity, blur, colors, font, grouping, clock format, …)

## Configuration

Settings are stored in `barcraft.json` next to the executable.

- `barcraft.default.json` is the commented reference. It lists every setting with an explanation and its allowed values.
- On first start it is copied to `barcraft.json`. You can edit that file by hand (`//` comments are allowed), and the running bar reloads it immediately.
- When the settings window saves, `barcraft.json` is rewritten without comments. Look settings up in `barcraft.default.json`.
- **Restore defaults** in the settings window sets exactly these default values.

## Updates

Barcraft checks for a new GitHub release shortly after it starts and then every 6 hours. When it finds one, it shows what's new and offers **Update now**, **Skip this version** or **Later**. An update downloads the new `Barcraft.exe`, checks it against its SHA-256 checksum, swaps it in and restarts the bar. Your settings stay as they are.

You can check by hand with right-click → **Check for updates…**. To switch the check off, go to Settings → All settings → **Check for updates**.

## Known limitations

- Notification-area icons (Wi-Fi, volume, …) are not supported yet, so they are not visible in **Replace** mode.
- Media control with cover art needs Windows 10 version 1809 or newer.

## Troubleshooting

If the bar is killed in **Replace** mode (a crash, or Task Manager), the Windows taskbar may stay hidden. Barcraft remembers the original state in `barcraft.state`:

- The next start in **Supplement** mode gives the Windows taskbar back.
- To fix it right away without restarting, press <kbd>Win</kbd>+<kbd>R</kbd> and run:

  ```
  C:\path\to\Barcraft.exe /restore
  ```

## Project structure

| File | Purpose |
|---|---|
| `App.cs` | Program start and central control (settings, one bar per monitor, shared services) |
| `BarForm.cs` | One bar on one monitor, fully custom-drawn with per-pixel transparency |
| `SettingsForm.cs` | Settings window |
| `Config.cs` | Settings classes, style and color presets, JSON loading and saving |
| `WindowTracker.cs` | Collects the open windows (shared by all bars) |
| `Media.cs` | Media: title, artist, cover and controls |
| `Stats.cs` | System monitors (CPU, GPU, RAM, disk, network, battery) |
| `Updater.cs` | Update check and self-update, version number |
| `Native.cs` | Windows API calls |
| `Util.cs` | Helpers: icons, launching, window control, drawing, formatting |
| `build.bat` / `release.bat` | Build and release scripts |

## Releasing a new version

1. In `Updater.cs`, raise `Version` (e.g. `"2.1.0"`) and the two `AssemblyVersion` numbers at the top of the file.
2. Run `build.bat`, then `release.bat`. The `release` folder now holds `Barcraft.exe` and `Barcraft.exe.sha256`.
3. On GitHub, draft a new release with the tag `v2.1.0` (the same number as `Version`), describe what's new, attach both files and publish it.

Pre-releases and drafts are ignored by the update check.

## License

Barcraft is free software: you can redistribute it and/or modify it under the terms of the [GNU General Public License v3.0](LICENSE) or (at your option) any later version.

It is distributed **without any warranty**. See [LICENSE](LICENSE) for details.
