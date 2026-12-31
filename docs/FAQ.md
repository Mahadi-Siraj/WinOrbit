# Frequently asked questions

Short answers, with links to the details. For how to use each feature, see the [user guide](USER-GUIDE.md).

## Is it safe? Windows says "Windows protected your PC"

That's SmartScreen, which warns about apps that aren't code-signed yet. WinOrbit isn't signed: certificates cost money, and WinOrbit is applying for free signing for open-source projects ([code signing policy](../CODE_SIGNING_POLICY.md)). Click **More info → Run anyway**.

You can check what you downloaded:

* Every release lists SHA-256 checksums (`SHA256SUMS.txt`). Compare with `Get-FileHash .\WinOrbit-Setup-<version>.exe`.
* Releases are built by GitHub Actions from the public source, never on a personal computer.
* WinOrbit installs for your user only, never asks for admin rights, and doesn't inject code into other apps.

The Microsoft Store version, once it's live, is signed by Microsoft and shows no warning.

## Does it send my data anywhere?

Not by default. With default settings WinOrbit makes **no network connections at all**. Weather, synced lyrics, the update check and AI chat with an online service each have their own switch, and every request shows in the request ledger (About & Diagnostics). There's no telemetry, no analytics and no account. The full list of what it reads and sends is in the [privacy audit](PRIVACY.md).

## How much memory does it use? Task Manager shows a different number

It depends on what you turn on. Measured with 3.1 on 30 December 2026, highest just after the start:

| Setup | Private memory |
|---|---|
| Default settings | 125 to 200 MB |
| Full setup: live glass over a moving wallpaper, all island tabs, a desktop full of widgets | 285 to 415 MB |

Idle CPU is about 0.1 % with the default settings; live glass over a moving wallpaper takes between about 0.4 and 2.5 %. Task Manager's default *Memory* column shows a smaller "active private working set", so it often reads lower than these figures. Opening the settings window raises memory for a while; closing it lets Windows take that back. **About & Diagnostics** shows WinOrbit's own numbers. Details: [test report](TEST-REPORT.md).

## Does it work on Windows 10?

It's built for Windows 10 (version 2004 or later) and Windows 11, 64-bit. Windows 10 uses WinOrbit's own glass where Windows 11 has Mica and Acrylic, and **Live glass** needs Windows 11. Windows 10 hasn't been tested on real hardware yet, so reports are very welcome ([open an issue](https://github.com/Mahadi-Siraj/WinOrbit/issues/new/choose)).

## Laptops, several monitors, display scaling?

The code supports them (one island per monitor, per-monitor DPI), but they haven't been tested on real hardware yet: only one desktop PC with one 1080p screen. Please report what you see.

## Why doesn't the game bar show FPS?

Counting frames needs either code running inside the game or admin-level event tracing. WinOrbit does neither, so the game bar shows CPU, GPU (with temperature on NVIDIA) and RAM only.

## Can it get me banned in a game with anti-cheat?

It does none of the things anti-cheat software looks for: no code is put into other programs, no hooks run inside them, no game memory is read, and there is no driver and no administrator rights. The game bar is an ordinary window lying on top, and its numbers come from Windows and the graphics driver, not from the game.

While the pointer is over the island, or the magnifying lens is open, WinOrbit listens to the mouse wheel from its own process, as many mouse tools do. It never moves the mouse or types for you; the only keys it presses are play, pause and skip, when you use its music controls.

No program can speak for every anti-cheat system. If a tournament allows no extra software, quit WinOrbit first (tray menu › **Quit WinOrbit**).

## Why doesn't it make my taskbar transparent?

On Windows 11 that's only possible by injecting code into Explorer, which WinOrbit refuses to do. Windows' own transparency effects and taskbar accent colour are on the Tweaks page.

What you can do is get it out of the way: **Tweaks › Automatically hide the taskbar** hides it until the pointer touches the edge, and maximised windows get the space back.

## Can it switch Do not disturb, airplane mode or Energy saver?

Windows offers apps no way to switch these, so those tiles open the right Windows settings panel instead. Wi-Fi, Bluetooth, night light, dark mode, the microphone and the rest switch the real setting.

## Notifications on the island: why a short delay?

The GitHub version asks Windows for new notifications every 2 seconds (10 during Do not disturb or a game, not at all while the screen is off or locked), because Windows only sends change events to Store-installed apps. The Microsoft Store version is told straight away. Windows asks once whether WinOrbit may read notifications.

## Is the AI chat free? Where does my key go?

The AI tab is off until you turn it on. With a model on your own PC (Ollama or LM Studio) it's free and nothing leaves your computer. With Claude or OpenAI you paste your own key and pay that service for what you use. The key is kept in **Windows Credential Manager**, not in WinOrbit's settings files. The chat isn't saved.

## Can my own scripts show things on the island?

Yes. Switch on **Live activities from your scripts and apps**, then send one line of JSON to the local pipe `WinOrbit.Island`. It's open only to your own Windows account. Format and examples: [PIPE-PROTOCOL.md](PIPE-PROTOCOL.md).

## Is it on the Microsoft Store or winget?

Not yet. The Store package is ready ([STORE.md](STORE.md)) and the winget submission is waiting for Microsoft's review ([packaging/winget](../packaging/winget/README.md)). Until then, download from [GitHub Releases](https://github.com/Mahadi-Siraj/WinOrbit/releases/latest).

## How do I uninstall it, and does it leave anything behind?

**Settings › Apps › Installed apps › WinOrbit › Uninstall** (no admin prompt). The uninstaller asks whether to put back Windows settings WinOrbit changed, and whether to delete your settings, themes and notes (default **No**). Rainmeter and its skins are never touched. For the portable version, quit from the tray and delete the folder. See [Uninstall and rollback](USER-GUIDE.md#uninstall-and-rollback).

## Who makes it?

One independent developer, with the code written by AI (Claude Code) and every change directed and tested by the developer. It's free and open source under GPL-3.0.
