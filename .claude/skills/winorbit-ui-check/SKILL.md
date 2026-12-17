---
name: winorbit-ui-check
description: Screenshot the real WinOrbit app across light/dark themes, island edges and Reduced Motion, safely (backs up and restores the owner's settings, captures only WinOrbit windows). Use after any visual change to the island, widgets, Control Centre or settings pages, or when the owner asks to see how something looks.
---

# Check WinOrbit's looks on the real app

**Safety first.** These are the owner's own settings and desktop.

* **Back up** before touching settings: `.\tools\user-data.ps1 -Backup -To <scratchpad>\ui-backup`. This copies `settings.json`, `data.json` and the `themes` folder.
* Put the whole run in `try { … } finally { .\tools\user-data.ps1 -Restore -To <scratchpad>\ui-backup }`, so the restore happens even if something fails. Restore also restarts the installed copy.
* **Capture only WinOrbit windows**: `.\tools\winshot.ps1 -Title '<exact window title>' -Out <scratchpad>\<name>.png`. Never capture the whole screen; it shows the owner's desktop and wallpaper.
* Drive the app through its own switches and UI Automation, never the owner's mouse or keyboard.
* Don't toggle Wi-Fi, Bluetooth, dark mode, night light or airplane mode. Use the island's previews instead.
* Screenshots stay in the scratchpad. Never commit or upload them.

**Useful switches** (all on `WinOrbit.exe`):

* `--startup`: start without opening the main window.
* `--demo <name>`: play an island preview, e.g. `--demo call` or `--demo gamebar`.
* `--page <id>`: open a settings page.
* `--quit`: close the running copy.

**Changing a setting for a shot:**

1. Stop WinOrbit.
2. Edit the backed-up JSON with `ConvertFrom-Json`.
3. Write it to `%APPDATA%\WinOrbit\settings.json`.
4. Start the build under test.

Typical fields: `ActiveThemeId` (e.g. a light theme such as `soft-light` and a dark one) and `General.ReducedMotion`.

**What to capture** (only the parts the change touched):

* Dark **and** light theme.
* Each island edge the change affects (top, bottom, left, right), and each shape it affects.
* Reduced Motion on.
* The longest realistic text, e.g. a long song title, to catch clipping.

**Then:**

1. Look at every image yourself first. Check:
   * text contrast;
   * clipping;
   * alignment;
   * spacing consistency;
   * whether it looks designed rather than generic (see the owner's design bar in memory).
2. Send the images to the owner with SendUserFile, one caption line each, and say what you checked.
3. Say what you could not check: animation feel, other DPI settings, other monitors, touch.
