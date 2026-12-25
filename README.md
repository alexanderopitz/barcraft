<div align="center">

<img src="docs/logo.svg" alt="Barcraft logo" width="128" height="128">

# Barcraft

**Build your own taskbar for Windows 10 and 11.**

Run it next to the Windows taskbar or let it replace it completely. Pick a style, choose your modules, arrange them the way you like, and every change shows up on the bar right away.

![Windows 10 | 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6)
![WinUI 3](https://img.shields.io/badge/WinUI%203-.NET%2010-512BD4)
![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)

[**Download the installer**](https://github.com/alexanderopitz/barcraft/releases/latest) · [Features](#features) · [Usage](#usage) · [Build from source](#build-from-source)

</div>

---

## Installation

1. Open the [latest release](https://github.com/alexanderopitz/barcraft/releases/latest) and download **`Barcraft-<version>-x64.msi`**.
2. Double-click it and follow the setup. Windows asks for permission, because Barcraft is installed for all users in `C:\Program Files\Barcraft`.
3. Barcraft starts right away and with Windows from then on. The settings open on the first start.

Nothing else is needed: .NET and the Windows App SDK are included in the installer.

> **"Windows protected your PC"?** The installer is not signed with a paid code-signing certificate yet, so SmartScreen does not know it. Click **More info**, then **Run anyway**. You can check the download against the `.sha256` file published next to it:
> ```powershell
> Get-FileHash .\Barcraft-2.0.0-x64.msi -Algorithm SHA256
> ```

**Updates:** Barcraft looks for new releases by itself and offers to install them (see [Updates](#updates)). Installing a newer MSI by hand works too. Your settings stay as they are.

**Uninstall:** Settings → Apps → Installed apps → Barcraft → Uninstall. If the Windows taskbar was replaced, it comes back.

## Features

- **Two looks:** *Floating* (rounded, hovering above the edge) or *Docked* (full width), at the bottom or top of the screen.
- **Windows 11 design:** Acrylic or Mica material, light or dark theme or following Windows, sharp at every display scaling.
- **Modules:** Start, pinned apps, open windows, media, CPU, RAM, GPU, VRAM, disk, network, battery, clock, show desktop, separators and spaces. Put any of them left, center or right, in any order.
- **Pinned apps and groups:** pin programs, files and folders (drag them from Explorer onto the bar), reorder them by dragging, and drop apps onto a group to keep them together.
- **Open windows:** click to show or minimize, middle-click to close, icons only if you like. Windows of one app can share a button: never, always, or only when the bar runs out of space.
- **Menus like the Windows taskbar:** right-click Start for the Win+X menu; right-click an app for its recent files, a new window, pin or unpin, and close.
- **Media:** cover, title and controls for whatever is playing (Spotify, browsers, …). Long titles scroll when you point at them.
- **System monitors:** CPU, RAM, GPU, VRAM, disk and network, from the same performance counters as Task Manager.
- **Several monitors:** a bar on the main monitor, on every monitor, or on one you choose. Each bar can list only the windows on its own screen.
- **Keep or replace the Windows taskbar.** In replace mode the Windows taskbar comes back whenever Barcraft exits, also after a crash.
- **Hide automatically:** never, always (shows at the screen edge), or smart (only while a window covers the bar). Hides for full-screen games and videos.
- **Automatic updates** from GitHub releases, checked against a SHA-256 checksum.
- **Settings app:** General, Modules, Pinned apps and About. Everything is saved at once.

## Usage

| Where | Action | Result |
|---|---|---|
| Start | Click / right-click | Start menu / the Win+X menu (Device Manager, Terminal, Shut down, …) |
| Pinned app | Click | Starts it, or brings its open window to the front |
| Pinned app | Middle-click | Starts another instance |
| Pinned app | Drag | Moves it; drop it onto a group to put it in there |
| Pinned group | Click | Menu with the apps in the group |
| Window button | Click | Shows or minimizes the window |
| Window button | Middle-click | Closes the window |
| Window button | Right-click | Recent files, new window, pin to bar, close |
| Media | Click title or cover | Brings the player to the front |
| CPU, RAM, GPU, disk | Click | Task Manager |
| Network | Click / right-click | Available networks / network settings |
| Clock | Click | Notifications and calendar |
| Empty spot on the bar | Right-click | Settings, Task Manager, Check for updates, Exit |
| Explorer | Drag a file or folder onto the bar | Pins it |

### Settings

Right-click the bar and choose **Barcraft settings**, or start Barcraft again from the Start menu.

The settings are stored in `%LocalAppData%\Barcraft\settings.json`. Changes you make to that file by hand show up while the bar runs. Unexpected errors are written to `error.log` in the same folder.

## Updates

Barcraft checks GitHub for a new release one minute after it starts and then every 6 hours. When there is one, the settings open on the About page with what's new and **Update now**, **Skip this version** or a link to the release. *Update now* downloads the installer, checks it against its SHA-256 checksum, installs it (Windows asks for permission) and starts Barcraft again.

To check by hand: right-click the bar → **Check for updates…**. To switch the automatic check off: Settings → About → *Check for updates automatically*.

## Troubleshooting

**The Windows taskbar stays hidden.** In replace mode Barcraft hides the Windows taskbar and gives it back when it exits. If Barcraft was killed, it gives it back at the next start. To get it back right away, press <kbd>Win</kbd>+<kbd>R</kbd> and run:

```
"C:\Program Files\Barcraft\Barcraft.exe" --restore
```

If Barcraft is running, this also switches it back to *keep the Windows taskbar*.

## Known limitations

- The icons of the notification area (Wi-Fi, volume, …) are not shown yet. In replace mode, use the network module, the clock (notifications) or <kbd>Win</kbd>+<kbd>A</kbd> (quick settings).
- Jump lists show an app's recent files, but not its own tasks such as *New private window*: Windows offers no way for other programs to read those.
- The installer is not code-signed yet (see [Installation](#installation)).

## Build from source

Requirements: Windows 10 1809 or newer and the [.NET 10 SDK](https://dotnet.microsoft.com/download). Everything else comes from NuGet.

```powershell
git clone https://github.com/alexanderopitz/barcraft.git
cd barcraft
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This publishes the app (self-contained) and builds the installer. **All build output goes to `%USERPROFILE%\barcraft-build`**, not into the source folder (set `BARCRAFT_BUILD_DIR` to change it). This keeps the repository clean and works with Windows *Controlled folder access*, which blocks build tools from writing into Documents.

| Output | Path |
|---|---|
| Installer and checksum | `barcraft-build\installer\Barcraft-<version>-x64.msi` (+ `.sha256`) |
| Published app | `barcraft-build\publish\win-x64\Barcraft.exe` |
| Debug build | `barcraft-build\artifacts\bin\Barcraft\debug_win-x64\Barcraft.exe` |

For development: `dotnet build src\Barcraft\Barcraft.csproj -p:Platform=x64` and start the debug build. A debug build never updates itself.

## Project structure

| Path | Purpose |
|---|---|
| `src/Barcraft/Program.cs` | Entry point, single instance, `--restore` |
| `src/Barcraft/App.xaml(.cs)` | Shared services, one bar per monitor, settings window |
| `src/Barcraft/Bar/` | The bar window, its modules and menus |
| `src/Barcraft/Settings/` | Settings window and pages |
| `src/Barcraft/Core/` | Settings, window tracking, icons, system stats, media, monitors, app bar, taskbar replacement, jump lists, updater, Windows API |
| `src/Barcraft/Themes/` | Styles for the bar and the settings |
| `src/Barcraft/Assets/Barcraft.ico.b64` | App icon as Base64 text, turned into `Barcraft.ico` at build time |
| `docs/logo.svg` | The logo for this page |
| `installer/` | WiX 6 MSI installer |
| `build.ps1` | Builds the app and the installer |
| `release.ps1` | Publishes a new version as a GitHub release |

## How this was built

Most of the code was written with the help of AI assistants. I defined the features and the design, tested the result and reviewed parts of the code.

- **Tested by hand:** Windows 11
- **Automated tests:** none yet

Found a bug? Please open an issue with your Windows version and monitor setup.

## License

Barcraft is free software: you can redistribute it and/or modify it under the terms of the [GNU General Public License v3.0](LICENSE) or (at your option) any later version. It is distributed **without any warranty**.
