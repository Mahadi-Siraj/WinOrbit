# Architecture

## Technology decision

| Option | Verdict | Reasoning |
|---|---|---|
| **WPF on .NET 10** (LTS, supported to Nov 2028; was .NET 8 until 1.3.2) | **Chosen** | Mature, GPU-composited (DirectX) retained-mode UI; per-pixel transparent top-level windows for the island and widgets; full Win32/COM interop; per-monitor DPI v2; ships in the Windows Desktop Runtime so the app itself has **no third-party dependencies**; framework-dependent build is ~2 MB. Idle cost is near zero because WPF only renders on change. |
| WinUI 3 / Windows App SDK | Rejected for this product | Excellent Mica/Acrylic, but transparent, borderless, non-activating overlay windows (needed for the island and desktop widgets) are poorly supported; each window hosts its own XAML island with a higher memory floor; unpackaged deployment adds the App SDK runtime. |
| Electron | Rejected | 150 MB+ per process, Chromium background activity, weak native integration — contrary to the performance and "native app" requirements. |
| Tauri / WebView2 | Rejected | Lighter than Electron, but every widget would be a WebView2 (~30–60 MB each); transparency and click-through on WebView2 are awkward; still a web stack wrapped in a window. |
| Composition API / raw Direct2D | Rejected | Best theoretical efficiency but would mean writing a UI toolkit; unjustified complexity. |

### How Liquid Glass is achieved

Windows provides real-time backdrop blur only for whole, non-layered windows (DWM Mica/Acrylic). The island and widgets must be layered (per-pixel alpha) windows to have rounded, shadowed, click-through edges, and DWM does not blur behind those. WinOrbit therefore uses a **wallpaper-sampled glass**:

1. `WallpaperEngine` decodes the wallpaper (or snapshots the live-wallpaper layer) off the UI thread, lays it out per monitor exactly as Windows does (Fill/Fit/Stretch/Center/Tile/Span), downsamples ×4, boosts saturation and applies a three-pass box blur (≈ Gaussian).
2. Each `GlassSurface` maps its own on-screen rectangle into that pre-blurred image (an `ImageBrush` viewbox), with a slight inward inset to imitate refraction.
3. Over the backdrop it layers: tint → wallpaper-gradient wash → accent glow → specular highlight → dark hairline → illuminated rim, plus an outside-only shadow.

Because widgets live on the desktop, the backdrop is exactly what is behind them. The cost is one blur per wallpaper change — **not per frame**. The main window uses the real DWM Acrylic/Mica backdrop (switchable), falling back to the same sampled glass on Windows 10.

## Modules

```
src/WinOrbit
├─ Program.cs             Entry point: `--agent` (coding-agent hooks) is answered here and exits before WPF loads; starts .NET's multicore JIT profile
├─ App.xaml(.cs)          Application shell: single instance, start-up order, tray, hotkeys, CLI (--page, --quit, --revert-tweaks)
├─ Hub.cs                 Service locator for long-lived services
├─ Core/                  Models (settings, themes, profiles, widgets) + Store (atomic JSON, debounced saves, local log)
├─ Interop/Native.cs      Every native function ([LibraryImport]) and COM interface, grouped by DLL
├─ Design/                Design system: ThemeEngine (13 themes, colour palettes, undo/redo), GlassSurface,
│                         Controls.xaml styles, Motion and Springs (reduced-motion aware), Physics and Touch,
│                         liquid-glass and liquid-lens shaders, RenderGuard (GPU fallback), Visuals, Dialogs
├─ Wallpaper/             WallpaperEngine, Palette extraction & colour maths, LiveWallpaper (Wallpaper Engine / Lively)
├─ Island/                Dynamic Island window (split into partials: live activities, cards, tabs, calendar, weather,
│                         shelf, side bubble, agents, AI chat, AI usage, notifications, recording pill),
│                         controller (one island per monitor), Control Centre deck, Music Mode
├─ Capture/               Copy text from screen (frozen screens + Windows OCR), screenshots and screen recording
│                         (Windows.Graphics.Capture → Windows' own H.264/AAC encoder, speaker loopback only)
├─ Game/                  Game bar: a click-through stats pill, left out of captures, no FPS
├─ Launcher/              Alt+Space launcher: app index, icons, calculator, unit conversion, typed commands
├─ Widgets/               Widget host window (drag/snap/resize/z-order), manager, the widget kinds, clock skins,
│                         WidgetLook (the shared widget design), Orbit letters
├─ Rainmeter/             Detection, read-only INI/skin scanning, documented bangs, .rmskin inspection
├─ WindowsIntegration/    Per-user appearance tweaks with backup/revert, accent colour, start-up entry, third-party info
├─ Services/              System monitor (PDH + NVML), media sessions, audio, brightness (DDC/CI), timers,
│                         foreground/fullscreen watcher, profiles & automation, the network gate (weather, lyrics,
│                         update check, AI chat), live glass and GPU capture, the file shelf, Windows notifications,
│                         AI usage, and the opt-in local pipe (cards, live activities, coding-agent sessions)
└─ Shell/                 Main window and its settings pages
```

### Features added in 3.0, and the shape each one takes

| Feature | Where | How it stays light and safe |
|---|---|---|
| Music Mode when nobody is at the PC | `Services/StepAway` | One timer that waits for the moment the PC could have been left, only while music plays and the option is on. Windows' own "keep the screen on" flag tells it that something is being watched. |
| Mark up a screenshot | `Capture/MarkupWindow`, `Markup`, `PrivateBits` | Marks are records in the picture's pixels, drawn by one function on screen and in the copy. Hidden areas are replaced by a few averaged, shaken colours, never blurred. |
| Magnifying lens | `Capture/ReadingLens`, `LensFeed` | Runs only while open. The whole screen stays on the graphics card; only the square under the glass is copied. Stops drawing when nothing under it moves, and looks 15 times a second while something else on the screen does. |
| Prayer times | `Services/PrayerTimes` | Sums from the sun's position, kept per day; no network and no package. The widget redraws once a minute while it is visible; the island asks on its own minute tick. |
| Pick a colour | `Capture/ColourPick`, `ColourName` | Runs only when asked for. The pixels come from the frozen picture; nothing is drawn while the pointer rests. |
| Copy text from screen | `Capture/TextGrab`, `ScreenText` | Runs only on the shortcut. One full-screen OCR pass, then a sharper one over the chosen lines; Windows' own offline OCR. |
| Screenshots and recording | `Capture/ScreenCapture`, `Recorder`, `Services/GpuCapture` | Photos are cut from one frozen picture; video capture runs only while recording. Video goes to Windows' hardware encoder through `MediaTranscoder`; sound is speaker loopback, never the microphone. |
| Music Mode | `Island/MusicMode/` | Its own window. The background drift stops when hidden and under Reduced Motion; the words draw only while something moves and sleep until the next change, with no polling. |
| Live activities from apps | `Services/AppActivities.cs`, `Services/IslandPipe.cs` | Same opt-in, current-user-only pipe as cards; closed sets of looks, icons and colours; in memory only. Format: [PIPE-PROTOCOL.md](PIPE-PROTOCOL.md). |
| AI chat | `Services/AiChat.cs`, `Island/IslandWindow.Chat.cs` | Off by default and costs nothing while off. Every request goes through `NetworkGate.SendAiAsync`; keys live in Windows Credential Manager. |
| AI usage | `Services/AiUsage.cs` | Reads Claude Code's own session files incrementally; the file watcher runs only while the Usage tab is on screen. |
| Notifications | `Services/WinNotifications.cs` | Windows' `UserNotificationListener`. Packaged builds get change events; unpackaged builds ask every 2 s (10 s while quiet), because Windows offers them nothing to watch. |
| Colour palettes | `Design/ThemeEngine.cs` (`Presets.Palettes`) | Plain theme data: background, text and accent per palette, with light flavours. |
| Game bar | `Game/GameBar.cs` | Samples the system monitor only while visible. No FPS, because that needs code inside the game. |

The reasons behind these choices are logged in [DECISIONS.md](DECISIONS.md).

## Efficiency rules the code follows

* **No polling when nobody is looking.** The system sampler runs only while a subscriber exists (a visible system widget, the island's system tab, the Home page). Pages unsubscribe in `Leave()`. The main window is destroyed when closed.
* **Event-driven state.** Wallpaper and theme changes come from `WM_SETTINGCHANGE` and a file watcher; foreground changes from `SetWinEventHook` (out-of-context: nothing is injected); media from the Windows media-session events.
* **Timers wake only on change.** Clocks schedule the next tick at the next minute boundary; the focus timer ticks only while running; the scheduled theme timer fires once at the next switch time.
* **Fullscreen pause.** When a fullscreen app is in front: the island hides, widget content stops, sampling stops, live-wallpaper snapshots are skipped.
* **Animations** are short `DoubleAnimation`s on transforms/opacity; the equaliser, call meter and music line follow the screen's own refresh (`Design/FrameLoop.cs`) while the level meter behind the call bars and the line is read 20 times a second, and only while there is sound and they are visible. The shape beside the song and Music Mode's visualizer share one listener on the speaker output (`Services/MusicEar.cs`), counted by who is looking: the last one to go closes it, because an open recording also keeps the PC awake.
* **Nothing runs for nobody.** With the screen off or locked, widgets, shapes, meters, live glass and the regular looks at Windows stop (`Services/Pace.cs`, `Hub.Power.ScreenChanged`). A look that Windows offers no event for comes further apart once nobody has touched the PC for a minute. The call bars stop drawing in a quiet room. Live glass follows the screen at full speed only while something moves behind glass that can be seen; otherwise it looks 10 times a second, or about 3 on a still screen, and glass covered by another app's window isn't drawn.

## Safety boundaries

* No DLL injection, no hooks inside other processes, no patched system files, no admin rights.
* No NuGet packages in the app: everything is .NET, WPF and Windows itself. Native calls all live in `Interop/Native.cs` as `[LibraryImport]`, so they can be audited in one place.
* Every network request goes through one gate (`Services/Network.cs`), is off by default and shows in the request ledger. Inputs from other programs arrive only through the opt-in pipe ([PIPE-PROTOCOL.md](PIPE-PROTOCOL.md)).
* Windows tweaks only write `HKEY_CURRENT_USER` values the Settings app itself writes, or call documented APIs (`SystemParametersInfo`, `SHAppBarMessage`, `IDesktopWallpaper`). Originals are backed up before the first change.
* Rainmeter: read-only access to its files; control only via documented bangs passed to `Rainmeter.exe`; packages installed by Rainmeter's own `SkinInstaller.exe` after WinOrbit shows the contents and warns about plugin DLLs.
