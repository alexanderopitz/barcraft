# Barcraft

**Build your own taskbar for Windows 10 / 11**, built on **WinUI 3** (Windows App SDK) with a proper **MSI installer**.

Barcraft follows the Windows 11 design: Acrylic or Mica material, Fluent controls, rounded corners, light and dark theme, sharp at every display scaling. Every change in the settings shows up on the bar right away and is saved automatically.

## Features (first version)

- **Styles:** Floating (rounded, hovering above the edge) or Docked (full width), at the bottom or top.
- **Material:** Acrylic, Mica or solid; light, dark or following Windows.
- **Modules:** Start, pinned apps, open windows, media, CPU, memory and clock. Show any of them, left, center or right, in any order.
- **Pinned apps:** drag programs, files and folders onto the bar, or right-click an open window and choose *Pin to bar*.
- **Open windows:** click to show or minimize, middle-click to close; works with Store apps and web apps (sharp icons through the shell).
- **Media:** cover, title and controls for whatever is playing (Spotify, browsers, …).
- **Space for the bar:** maximized windows stop at the bar; the bar steps aside for full-screen apps.
- **Settings app** with General, Modules, Pinned apps and About pages.
- **Single instance:** starting Barcraft again opens its settings.
- **Installer:** per-machine MSI with Start menu entry, start with Windows, clean uninstall and upgrades.

Settings are stored in `%LocalAppData%\Barcraft\settings.json` (hand edits are picked up while the bar runs). Unexpected errors are written to `error.log` in the same folder.

## Build

Requirements: Windows 10 1809+ / 11, the [.NET 10 SDK](https://dotnet.microsoft.com/download). Everything else comes from NuGet.

```powershell
.\build.ps1
```

This publishes the app (self-contained: .NET and the Windows App SDK are included, nothing else has to be installed) and builds the installer.

**All build output goes to `%USERPROFILE%\barcraft-build`**, not into the source folder (set `BARCRAFT_BUILD_DIR` to change it). This keeps the repository clean and works with Windows *Controlled folder access*, which blocks build tools from writing into Documents.

| Output | Path |
|---|---|
| Installer | `barcraft-build\installer\Barcraft-<version>-x64.msi` |
| Published app | `barcraft-build\publish\win-x64\Barcraft.exe` |
| Debug build | `barcraft-build\artifacts\bin\Barcraft\debug_win-x64\Barcraft.exe` |

For development: `dotnet build src\Barcraft\Barcraft.csproj` and start the debug build, or open the folder in Visual Studio.

## Project structure

| Path | Purpose |
|---|---|
| `src/Barcraft/Program.cs` | Entry point, single instance |
| `src/Barcraft/App.xaml(.cs)` | Shared services, bar and settings window |
| `src/Barcraft/Bar/` | The bar window and its modules |
| `src/Barcraft/Settings/` | Settings window and pages |
| `src/Barcraft/Core/` | Settings storage, window tracking, icons, system stats, media, app bar, Windows API |
| `src/Barcraft/Themes/` | Styles for the bar and the settings |
| `src/Barcraft/Assets/Barcraft.ico.b64` | App icon as Base64 text, turned into `Barcraft.ico` at build time |
| `installer/` | WiX 6 MSI installer |
| `build.ps1` | Builds app and installer |

## Releasing a new version

1. Raise `BarcraftVersion` in `Directory.Build.props` (e.g. `2.1.0`).
2. Run `.\build.ps1`.
3. Attach `Barcraft-2.1.0-x64.msi` to a GitHub release. Installing it replaces the older version and keeps the settings.

## Not yet included

Planned, and available in the earlier WinForms version: GPU, VRAM, disk, network and battery monitors, multiple monitors, auto-hide, replacing the Windows taskbar, pinned groups, a launcher, and automatic updates.

## License

GNU General Public License v3.0 or later. See `LICENSE` in the Barcraft repository.
