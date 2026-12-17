# WinOrbit on the Microsoft Store

How the Microsoft Store version is built and how to publish it. The Store version is the same app as the GitHub version, packaged as MSIX. After the Store certifies it, Microsoft signs the package, so people who install it from the Store see no SmartScreen warning. It costs nothing: an individual developer account is free.

The GitHub installer and portable zip are separate and stay **unsigned** for now ([CODE_SIGNING_POLICY.md](../CODE_SIGNING_POLICY.md)). Only Store installs are signed, and the Store signs them.

## What's different in the Store version

| | Installer / portable (GitHub) | Microsoft Store |
|---|---|---|
| Settings and data | `%APPDATA%\WinOrbit` (portable: `Data` beside the exe) | `%LOCALAPPDATA%\Packages\<package family>\LocalState`. On first start it **copies** the installer version's settings, themes, profiles, sets, notes and Windows-settings backup there, so nothing has to be set up again. The installer version's files are left alone. |
| Start with Windows | `HKCU\…\Run` entry | The package's startup task. It is off until the person turns it on. It also shows in **Settings › Apps › Startup**, and a switch-off there wins. |
| Updates | Opt-in check against GitHub; the card links to the download | The same opt-in switch asks the **Microsoft Store** instead (through Windows' Store service), 5 minutes after every start and then every 48 hours. The card's **Update** button lets the Store download and install it. The Store may also update the app by itself, as it does other apps. |
| Live glass | Starts when turned on | Windows asks the person twice the first time ("Let WinOrbit take screenshots or record the screen?", then the screenshot border). If either answer is no, live glass stays off and Settings says how to allow it. It never runs with a coloured frame round the screen. |
| Windows Tweaks, dark-mode tile, night light | Change Windows' settings | The same, as long as the Store approves the `unvirtualizedResources` capability. A build made with `-Virtualized` opens Windows Settings for these instead (see below). |
| Uninstall | Asks whether to revert Windows settings and whether to delete your data | No questions. Windows deletes WinOrbit's data folder, and Windows settings WinOrbit changed stay as they are. Use **Windows Tweaks › Revert all** first; the Tweaks page says so. |
| Command line (`--page`, `--profile`, `--demo`, `--screenshot`, `--shelf`, `--memory-report`, `--quit`, `--agent`) | The exe's path | `WinOrbit.exe` works from anywhere, through an app alias in `%LOCALAPPDATA%\Microsoft\WindowsApps`. **Copy setup** for AI coding tools uses that alias, because the program folder changes with every Store update. |
| .NET 10 | The installer needs the .NET 10 Desktop Runtime | Included in the package (self-contained) |

The code that decides all of this is in `src/WinOrbit/Core/AppPackage.cs`. It runs only when Windows reports a package identity, so the GitHub builds behave exactly as before.

### Why `unvirtualizedResources`

Windows keeps a packaged app's writes to `HKEY_CURRENT_USER` in a private copy that only that app sees, unless the package switches this off. WinOrbit's Windows Tweaks, the island's Dark mode and Night light tiles, and **Use WinOrbit accent for Windows** all write the same per-user values as the Settings app. Without the capability, Windows itself would not change. WinOrbit would also read its private copy back and think it had worked.

So the package asks for `unvirtualizedResources` with `RegistryWriteVirtualization` disabled. This is a restricted capability, so the Store must approve it (justification text below). File-system virtualization is left on: WinOrbit keeps its own files in the package folder.

If certification refuses it, build with `-Virtualized` and submit again. WinOrbit reads its own manifest at start. When the capability is missing, the Tweaks page shows its switches greyed out with shortcuts to Windows Settings, and the Dark mode and Night light tiles open the matching Settings page. Animation effects and taskbar auto-hide still work, because they use Windows APIs rather than the registry.

## Build the package

You need PowerShell 7, the .NET 10 SDK and Microsoft's packaging tools (MakeAppx and MakePri):

```powershell
.\tools\build-msix.ps1 -GetTools     # first time only, if the Windows SDK isn't installed: downloads Microsoft.Windows.SDK.BuildTools (~21 MB) into the NuGet cache
.\tools\build-msix.ps1               # tests, then artifacts\msix\WinOrbit_<version>.0_x64.msix and WinOrbit_<version>.0.msixupload
```

No Windows SDK on your PC? GitHub can build it: **Actions › Store package › Run workflow**. When the run finishes, download **winorbit-msixupload** from its page. It runs only when you start it, and publishes nothing.

Options:

* `-Virtualized` leaves out `unvirtualizedResources` (see above). In the GitHub workflow, tick the box of the same name.
* `-Arch x64,arm64` also builds a native ARM64 package and puts both in a bundle. Without it, ARM64 PCs with Windows 11 run the x64 package through emulation. The ARM64 build has not been tested on ARM hardware.
* `-Sign` also writes `*.test.msix`, signed with a new throwaway certificate, for testing on your own PC (next section). The certificate is deleted from the certificate store right after signing; only its public part is kept, as `WinOrbit-test.cer`.
* `-LayoutOnly` stops after the package folder `artifacts\msix\layout-x64`.

The version comes from `VERSION` (2.0.0 → 2.0.0.0; the Store needs the fourth number to be 0). The identity comes from `packaging/msix/StoreIdentity.json`, the manifest template is `packaging/msix/AppxManifest.xml`, and the logos are in `packaging/msix/Assets`. Redraw the logos with `pwsh -STA -File tools/make-brand.ps1 -MsixDir packaging/msix/Assets`.

## Test it on your own PC (optional)

A package needs a trusted signature to install, except in Developer Mode. Two ways to test:

* **Developer Mode (simplest, nothing to trust):** turn on **Settings › System › For developers › Developer Mode**. Then run `.\tools\build-msix.ps1 -LayoutOnly -SkipTests` and `Add-AppxPackage -Register artifacts\msix\layout-x64\AppxManifest.xml`. WinOrbit (Store version) appears in Start. To remove it, run `Get-AppxPackage *WinOrbit* | Remove-AppxPackage`, then turn Developer Mode off again if you like.
* **Signed test copy:** build with `-Sign`, add `WinOrbit-test.cer` to **Local Machine › Trusted People** (admin), then open the `.test.msix`. Remove the certificate afterwards. Only do this on your own PC.

Quit the GitHub version first: only one WinOrbit runs at a time.

## Publish on the Microsoft Store: step by step

### 1. Developer account (once)

1. Go to **storedeveloper.microsoft.com** and choose the free **individual** account.
2. Microsoft checks the account holder's identity with a government ID and a selfie. The account holder must meet Microsoft's account requirements, including age.
3. Pick the **publisher display name** carefully: it shows on the Store page under the app name. A name like `mssatalite` is fine; it doesn't have to be a real name.

### 2. Reserve the name

1. In Partner Center: **Apps and games › New product › MSIX or PWA app**.
2. Reserve **WinOrbit**. If it's taken, try "WinOrbit – Dynamic Island", and change `DisplayName` in `packaging/msix/AppxManifest.xml` to match.

### 3. Copy the identity into the repository

1. Open the app, then **Product management › Product identity**.
2. Copy these three values into `packaging/msix/StoreIdentity.json`:
   * `Package/Identity/Name` → `IdentityName`
   * `Package/Identity/Publisher` → `Publisher` (starts with `CN=`)
   * `Package/Properties/PublisherDisplayName` → `PublisherDisplayName`
3. They are not secret; commit them. The build warns while the placeholders are still there, and Partner Center refuses a package with placeholder values.

### 4. Build

Run `.\tools\build-msix.ps1`. The file to upload is `artifacts\msix\WinOrbit_<version>.0.msixupload`.

### 5. Fill in the submission

Start a submission from the app's overview page.

**Pricing and availability:** Free. All markets. Visibility: public.

**Properties:**

* Category: **Personalization** (subcategory, if asked: none). **Utilities & tools** also fits.
* Privacy policy URL: `https://github.com/Mahadi-Siraj/WinOrbit/blob/main/docs/PRIVACY.md`
* Website: `https://github.com/Mahadi-Siraj/WinOrbit`
* Support contact: `https://github.com/Mahadi-Siraj/WinOrbit/issues`
* System requirements: Windows 10 version 2004 or later; Windows 11 recommended (live glass needs it). Keyboard and mouse.
* Product declarations: tick only what is true. Don't tick the accessibility statement unless it has been tested.

**Age ratings:** answer the questionnaire for an app that is not a game. WinOrbit has no violence, no user-generated content shared with others, no chat, no purchases, does not share the user's location, and opens web pages only in the user's own browser. The usual result is 3+ / Everyone.

**Packages:** upload the `.msixupload`. Device family: Desktop only.

**Store listing (English, United States):** use the draft below. Then:

* **Screenshots** (PNG, at least 1366 × 768; up to 10). From `docs/assets`, two are big enough: `shot-liquid.jpg` (1650 × 950) and `shot-desktop.jpg` (1600 × 900). Save them as PNG first. The island close-ups (`shot-media.png`, `shot-controls.png`, `shot-calendar.png`, `shot-weather.png`, `shot-agents.png`) are about 760 px wide. Place them on a 1920 × 1080 background before uploading, or take new full-screen shots.
* **Store logo** (optional): `docs/assets/winorbit-512.png`.
* **Trailer** (optional): the 2.0 Short is vertical. The Store wants 16:9, so leave it out unless there is a landscape cut.

**Submission options › Restricted capabilities:** Partner Center asks why the package needs them. Paste:

* **runFullTrust:** "WinOrbit is a classic desktop app (WPF on .NET 10) packaged as MSIX. It draws a Dynamic Island and desktop widgets as always-on-top windows, has a tray icon and global keyboard shortcuts, and reads media sessions, audio levels and system counters. These need the full-trust desktop app model."
* **unvirtualizedResources:** "WinOrbit's Windows Tweaks page and quick tiles change the user's own Windows appearance settings, only when the user asks: dark or light mode, accent colour, transparency, taskbar alignment and buttons, and night light. These are the per-user values under HKEY_CURRENT_USER that the Windows Settings app writes. With registry virtualization the writes would stay private to the app, and Windows would not change. WinOrbit never changes machine-wide settings. It backs up each original value and offers Revert all. Only registry write virtualization is disabled; WinOrbit's own files stay in the package's LocalState folder."

**Notes for certification:** "No account or sign-in. WinOrbit starts with its settings window and a Dynamic Island at the top of the screen; closing the window keeps it in the tray. All internet features (weather, lyrics, the update check through the Microsoft Store) are off by default and need Settings › Privacy & network. Windows Tweaks (sidebar, with Settings › Settings mode › Advanced) changes per-user appearance settings and can revert them. Live glass (Appearance, off by default) captures the screen behind WinOrbit's own glass to blur it; it asks for Windows' screen-capture permission first and keeps nothing."

### 6. Submit

Certification usually takes a few days. If it fails:

* **unvirtualizedResources refused:** build with `.\tools\build-msix.ps1 -Virtualized`, upload the new `.msixupload`, remove that capability's justification, and submit again.
* **Anything else:** the report names the test that failed. Fix it and resubmit with the same version, or a higher one if a package was already published.

### 7. Updates

Change `VERSION` as usual, run `.\tools\build-msix.ps1`, and upload the new `.msixupload` in a new submission. The Store delivers it. The version must be higher than the one in the Store.

## Draft Store listing

**Product name:** WinOrbit

**Short description** (shown first):

> A Dynamic Island, a Control Centre, widgets and liquid glass for Windows. Free, open source, with no ads, accounts or telemetry.

**Description:**

> WinOrbit brings a Dynamic Island to the top of your screen. It shows what's playing with the album's colours, your volume and brightness, charging, timers, calendar reminders, connected headphones and more, then gets out of the way. Click it to open a Control Centre with Wi-Fi, Bluetooth, dark mode, night light, volume by app and a focus timer.
>
> Desktop widgets sit right on your wallpaper: clocks in 17 skins, now playing, a music line, system meters, weather, notes and tasks. Pick a ready-made desktop set or arrange your own; every widget lines up on the same grid.
>
> The glass is the point. Liquid glass bends your wallpaper round its thick, rounded rim like a real lens, and on Windows 11 it can show the windows behind it as well. Themes follow your wallpaper's colours, or design your own in the Liquid Glass Editor.
>
> Also inside: a fast launcher (Alt+Space) for apps, settings, maths, timers and reminders; clipboard history; profiles that switch your whole setup; optional Windows tweaks for dark mode, accent colour and the taskbar, each with one-click revert; and a Rainmeter manager.
>
> Private by design: no telemetry, no analytics, no accounts, no ads. With default settings WinOrbit never connects to the internet. Weather and synced lyrics are opt-in, and every request shows in a ledger.
>
> Light on your PC: WinOrbit waits for Windows to report a change instead of checking all the time, and stops any work for things you can't see.
>
> Free and open source (GPL-3.0). Source, user guide and privacy audit: github.com/Mahadi-Siraj/WinOrbit

**Features** (one per line in Partner Center):

* Dynamic Island with live activities: media, volume, charging, timers, reminders, devices
* Control Centre: Wi-Fi, Bluetooth, dark mode, night light, volume by app
* Liquid glass that bends your wallpaper like a lens
* Desktop widgets and ready-made desktop sets
* 17 clock skins
* Launcher with calculator, unit conversion, timers and reminders
* Themes that follow your wallpaper, and a theme editor
* Windows tweaks with one-click revert
* No telemetry, accounts or ads; offline by default

**What's new in this version:** First release on the Microsoft Store: the full WinOrbit 2.0, signed and installed by the Store.

**Search terms** (up to 7): dynamic island, widgets, desktop customization, liquid glass, control center, clock widget, launcher

**Copyright and trademark info:** © WinOrbit contributors. Licensed under GPL-3.0.

**Additional license terms:** `https://github.com/Mahadi-Siraj/WinOrbit/blob/main/LICENSE`

## What was checked for the package

How each part of WinOrbit behaves once it runs from a package. Covered by unit tests (`StorePackageTests`), and tried on 1 December 2026 on Windows 11 (build 26300) with a Developer Mode install of the x64 package (placeholder identity, so not signed by the Store). MakeAppx accepted the manifest and packed it (82 MB).

| Area | Result |
|---|---|
| Starting | Ran with its package identity; started in about 1.7 s on the first start. |
| Settings and data | **Tried.** The first start copied 8 files from `%APPDATA%\WinOrbit` (logs and `startup.jitprofile` left out) into LocalState, and `%APPDATA%\WinOrbit` was unchanged afterwards. Kept in LocalState on purpose: new files under `%APPDATA%` would go to a hidden per-package copy (seen in the test), which Explorer wouldn't show. |
| Start with Windows | **Tried.** The switch turned the startup task on (Windows' state 2, "enabled") with no prompt. The installer version's Run entry was left alone. Not tried: an actual sign-in. Windows starts the task with no arguments, so WinOrbit asks Windows how it was started (`AppInstance.GetActivatedEventArgs`) to start quietly in the tray, as `--startup` does. |
| Updates | **Tried:** Settings shows the Store wording, and the automatic check ran exactly 5 minutes after start. The Store answered `0x803FB112` because it doesn't list a test install, so the check only wrote a line in the log, as intended. Finding and installing a real update can only be tried once WinOrbit is on the Store. |
| Windows Tweaks, dark mode, night light, accent | **Tried:** a test value written from inside the package reached the real `HKEY_CURRENT_USER` (then deleted). Needs `unvirtualizedResources` (see above), with a fallback to Windows Settings. |
| Live glass (Windows 11) | **Tried.** Without Windows' permission it ran with a thin coloured frame round the screen (pink on this build). Now WinOrbit asks first: Windows showed "Let WinOrbit take screenshots or record the screen?" and the border question; after **Yes** to both, live glass ran with no frame. |
| Programs WinOrbit opens | **Tried:** Explorer opened from **Open data folder** ran outside the package, like any program. Rainmeter, the browser and files open the same way, so their own settings aren't kept in WinOrbit's package. |
| Command-line switches, AI-tool hooks | **Tried:** `WinOrbit.exe --page settings` through the app alias opened Settings in the running copy; `--agent` with a JSON line on standard input returned 0. |
| Uninstall | **Tried:** removing the package deleted its data folder, alias and startup task; nothing else was touched. There is no `--revert-tweaks` prompt, so the Tweaks page reminds people to **Revert all** first. |
| Single instance, tray icon, global hotkeys, the local pipe | The app runs as a full-trust desktop app; the island pipe opened as usual. |
| Rainmeter | Read-only access to Rainmeter's files and documented commands; not tried (Rainmeter wasn't running). |
| Wi-Fi and Bluetooth tiles, Bluetooth cards | Declared as the `radios` and `bluetooth` device capabilities. `radios` read as allowed inside the package. |
| Windows App Certification Kit | Not installed on the development PC. Partner Center runs the same checks when you submit. |
