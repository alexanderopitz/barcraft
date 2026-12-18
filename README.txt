BARCRAFT 2.0 – build your own taskbar for Windows 10 / 11
==========================================================

INSTALL
1. Unpack the ZIP, e.g. to C:\Tools\Barcraft
2. Double-click build.bat -> this creates Barcraft.exe
   (nothing needs to be installed). If SmartScreen warns you:
   "More info" -> "Run anyway".
3. Start Barcraft.exe.

CONFIGURE EVERYTHING
Right-click an empty spot on the bar -> "Settings..."
- Quick start: style (Bar, Dock, Glass, Minimal), color scheme,
  monitor (Primary / All / Monitor 1, 2 ...), top/bottom,
  supplement or replace the Windows taskbar, auto-hide
  (Never / Always / Smart), hide for full-screen apps, autostart
- Modules: what is shown and in which order
  (Start, Pinned, Windows, Media, CPU, GPU, VRAM, RAM, Disk,
  Network, Battery, Clock, Desktop, Spacer, Separator)
- Pinned: programs, your own groups and folders, reorder by
  dragging
- Look: show open programs as icons only, spacing (compact <-> airy)
- All settings: every detail (height, width, spacing, corners,
  opacity, blur, colors, font, grouping, clock format ...)
Everything is visible live right away. "Cancel" undoes it.
The settings are stored in barcraft.json next to the .exe.

USING THE BAR
- Pinned items: click starts (or brings up the running window),
  middle click starts a new instance, right-click = menu.
  Drag = reorder, drag onto a group = put it into the group.
  Drag files/folders from Explorer onto the bar = pin them.
- Windows: click = show/minimize, middle click = close,
  right-click = menu (also "Pin to bar").
  Icons only: right-click an empty spot -> "Open windows: icons only".
- Media: clicking the cover/title brings the player to the front.
- Clicking a system monitor opens Task Manager.

NOTES
- Media control with cover needs Windows 10 (1809) or newer.
  build.bat tries this automatically and otherwise builds the
  simple mode (title from the window, control via media keys).
- GPU values come from the Windows performance counters (same as
  Task Manager).
- Notification area icons (Wi-Fi, volume) are not available yet,
  so in "Replace" mode they are not visible.
- If the bar is killed in "Replace" mode (crash, Task Manager), it
  remembers the original state in barcraft.state. The next start
  in "Supplement" mode gives the Windows taskbar back. Immediate
  fix without restarting: Win+R -> path\Barcraft.exe /restore

CONFIGURATION FILE
- barcraft.default.json is the commented default configuration:
  every setting with an explanation and its allowed values.
- On first start it is copied to barcraft.json. You may edit that
  file by hand (comments with // are allowed); the running bar
  reloads changes immediately.
- When the settings window saves, barcraft.json is rewritten
  without comments. Look things up in barcraft.default.json.
- "Restore defaults" in the settings window sets exactly these
  default values.

UPDATES
- Barcraft looks for a new version on GitHub shortly after start
  and every 6 hours. If there is one, it shows what's new and asks:
  "Update now", "Skip this version" or "Later".
- "Update now" downloads the new Barcraft.exe, checks it, swaps it
  in and restarts the bar. Your settings stay as they are.
- Check by hand: right-click the bar -> "Check for updates…".
  Switch off: Settings -> All settings -> "Check for updates".
- The folder must be writable (not under C:\Program Files).

PUBLISHING A NEW VERSION (for the maintainer)
One-time: in Updater.cs set GitHubRepo to your repository,
e.g. "yourname/barcraft". As long as it is empty, the update
check is switched off.
For every release:
1. In Updater.cs raise Version (e.g. "2.1.0") and the two
   AssemblyVersion numbers at the top of the file.
2. Run build.bat, then release.bat. The folder "release" now holds
   Barcraft.exe and Barcraft.exe.sha256.
3. On GitHub: Releases -> "Draft a new release", tag "v2.1.0"
   (same number as Version), write what's new in the description,
   attach both files, "Publish release".
Pre-releases and drafts are ignored by the update check.

LICENSE
Barcraft is free software: you can redistribute it and/or modify it
under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
It is distributed WITHOUT ANY WARRANTY. See the file LICENSE for
the full text of the GNU General Public License v3.
