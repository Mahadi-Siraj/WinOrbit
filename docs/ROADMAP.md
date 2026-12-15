# WinOrbit roadmap — what people want, and what's next

17 November 2026, updated 11 December 2026. What happens next, in order, is decided in [PLAYBOOK.md › What comes next](PLAYBOOK.md#what-comes-next); this page is the history and the backlog behind it. The tick-box list of everything built and planned is [FEATURES.md](FEATURES.md). Based on: Reddit threads about Windows Dynamic Island apps (NabyScape, Notchify, Dyno, Dynamic Edge, BuildNotch and the Windhawk island mod), Windows Central, MakeUseOf and Windows Forum coverage of those apps, and 2026 "best Windows customisation tools" round-ups.

## The goal

**One free, private, lightweight app instead of six.** People currently stack several separate tools, and the round-ups themselves warn that stacking hurts performance and stability:

| What people install today | What it does | In WinOrbit |
|---|---|---|
| A Dynamic Island app (Notchify, NabyScape, Dynamic Edge …) | Media, timers, live activities | ✅ Island |
| Rainmeter / widgets | Clock, system, media on the desktop | ✅ Widgets (+ Rainmeter manager) |
| FluentFlyout / ModernFlyouts | Nicer volume and brightness pop-ups | ✅ Volume and brightness meter in the island |
| Ditto / Win+V | Clipboard history | ✅ Clipboard tab (opt-in, private) |
| EarTrumpet / SoundSwitch | Volume per app, switch speakers ↔ headphones | ✅ Mixer and output devices in the Control Centre |
| Dropover-style shelves | Park files while you work | ✅ File shelf |
| TranslucentTB | Transparent or blurred taskbar | ❌ Needs code injected into Explorer — refused (see Wave 2) |
| Flow Launcher / PowerToys Run | Search apps, calculate, open settings | ✅ Launcher (Alt+Space) |
| f.lux / night-light toggles, Awake | Quick system switches | ✅ Quick tiles |
| Wallpaper Engine colour matching | Glass that fits the wallpaper | ✅ |

## What users said they want (and where WinOrbit stands)

**Wanted, and now built**
* Media in the island with album art → ✅. **Live synced lyrics** (the most-praised NabyScape feature, and asked for YouTube too) → ✅ opt-in via LRCLIB; works with any player that tells Windows the title and artist, including YouTube in a browser when the page publishes them.
* **Clipboard history and file shelf** (Notchify, NabyScape, Dynamic Edge all added them) → ✅.
* **Mic/camera privacy indicators** (Notchify) → ✅ orange/green dot with the app's name.
* **Volume HUD** (Dyno, ModernFlyouts) → ✅.
* Focus/Pomodoro timer, calendar, notes → ✅ (already there).
* System stats, CPU/GPU/temperature → ✅ (already there).
* **Hover delay** so the island doesn't open by accident (Dynamic Edge) → ✅.
* **Per-feature toggles** ("a toggle for each effect is more useful than more features") → ✅ every live activity has its own switch.
* **Low RAM/CPU** — the #1 complaint in threads (Notchify had a CPU problem; NabyScape users ask "how much RAM?") → ✅ measured: 0.05 % CPU and ~69 MB at idle, no polling.
* **Free, no paywall** (Dynamic Edge locks launcher slots behind $4.99) → ✅ everything free.
* **Privacy** → ✅ zero network by default, no telemetry, every request logged.

**Wanted, not built yet — next waves**

Wave 2 — **done** (17 Nov 2026):
1. ✅ **Spotlight-style launcher** (Alt+Space): apps with icons, settings, actions, profiles, recent files, calculator, unit conversion, web search.
2. ❌ **Taskbar styling — not possible within the rules.** Tested on this PC: Windows 11 ignores the documented accent call on its taskbar (pixels identical before/after). TranslucentTB-style results need code injected into Explorer, which WinOrbit refuses to do. Windows' own Transparency effects and taskbar accent colour remain on the Tweaks page.
3. ✅ **Charging, low battery, Energy Saver and brightness activities** (laptop hardware still to be tested).
4. ✅ **First-run welcome** with starting styles.
5. ✅ **Settings search**, plus the same settings in the launcher.
6. ✅ Also: **VLC and other classic players**, **seek bar / ±10 s**, **Control Centre** with 12 tiles (microphone, energy saver, airplane, DND added).
7. ⏳ **Island on other edges and cursor-follow** — moved to Wave 3.

Wave 3 (reach and trust):
7. **ARM64 build** (requested in threads). Cross-compiling is easy; it can't be tested without ARM hardware.
8. **Code signing.** Unsigned self-contained .NET installers get flagged by Windows Defender (a top complaint in the NabyScape thread). This needs a certificate (cost) or the Microsoft Store.
9. **Languages** — Spanish and others were asked for.
10. ✅ **Notifications in the island** — built in 2.1. Windows asks the user once; the Store package gets change events, and the GitHub builds ask Windows for the list every 2 seconds (10 during Do not disturb or a game), because unpackaged apps get no events. Clock-app alarms and timers show up the same way, as notifications.
11. **Do not disturb on/off from the island** — Windows 11 keeps DND state in an undocumented kernel store with no public API; revisit if Microsoft documents one.

Wave 4 — **done in 1.2** (18 Nov 2026): liquid spring motion, every screen edge, shapes, album colours, calendar events with reminders, weather tab, connection and radio cards.

Wave 5 — **done in 1.3** (built 18–19 Nov 2026, released 19 Nov 2026):
* ✅ **Volume by app** and a one-click **output device** switch in the Control Centre.
* ✅ **Screenshot cards** and **finished-download cards** (click to open, drag into a chat, show in folder; programs are never started from a card).
* ✅ **Rain soon** card (opt-in, uses the weather the user already turned on).
* ✅ **Calendar import** from `.ics` files (Outlook, Google, Apple exports; repeating events) — no accounts.
* ✅ **Keyboard language** card for people with more than one keyboard.
* ✅ **Bluetooth battery** on the "Connected" card, when the device reports it to Windows (🧪 no Bluetooth headset on the test PC; checked with the preview).
* ✅ **Smarter lyrics matching**: "Artist - Song (Official Video)" titles from video sites are cleaned and split.
* ✅ **Check for updates** button — only when clicked, through the network gate.
* ✅ **Timers from the launcher** — `timer 5 min`, `focus 50`, `stopwatch`; a "Timer done" card when a countdown ends.
* ✅ **Reminders from the launcher** — `remind me in 20 min to stretch`, `remind me at 6pm to call mom`; one card on that minute, kept in the island's calendar.
* ✅ **World time in the launcher** — `time in Tokyo`, `dhaka time`; offline, from Windows' time-zone data.
* ✅ **Clipboard search in the launcher** — `clip`, `clip invoice` (🧪 unit-tested; not yet checked on screen).
* ✅ **Microphone pill** — during a call the capsule shows the app, your voice level and Windows' own mute (🧪 checked with the preview; no real call yet).
* ✅ **Swipe to skip** — two-finger sideways swipe or a tilted wheel on the island (🧪 the gesture reaches the skip code; not yet tried with music playing).
* ✅ **Side bubble** — short alerts split off beside a busy capsule and flow back in.
* ✅ **Curved glass edges** — a GPU shader bends the wallpaper round the rim of every glass surface; off under software rendering.
* ✅ **Live glass** (opt-in, Windows 11) — glass shows the windows behind it through Windows' screen capture, shrunk on the graphics card; WinOrbit's glass windows leave screenshots while it's on.
* ✅ **Cards from your scripts and apps** — opt-in local pipe, current user only, plain text naming the sender, rate-limited.
* ✅ **Coding agents** (opt-in) — an Agents tab for Claude Code, Codex and your own tools, fed by their hooks through the same pipe (see Wave 6, item 1).
* ✅ Copy a setup summary for bug reports; backups leave out Windows-tweak originals; accessibility fixes; island code split into smaller files; render check no longer misfires while the monitor is off.
* 📦 winget manifest prepared in `packaging/winget/` (not submitted).

Wave 6 — **proposed** (19 Nov 2026), from a sweep of what Notchify 5.9, NotchPixel, Halo, V-Notch, Dynamic Edge, BuildNotch, Nusa, Isle and DynamicBar list on their own pages. Already matched and not repeated here: open on click, Caps Lock / keyboard-language alerts, slim capsule, pinned clipboard items, per-app mixer, output switch, Bluetooth battery, file shelf, reminders, world clock, swipe to skip, liquid glass, published SHA-256 checksums.

Fits the rules, in suggested order:
1. ✅ **Coding-agent tab** (NotchPixel, Halo, BuildNotch, V-Notch) — built 19 Nov 2026, off by default. One row per session of Claude Code, Codex or any tool with hooks: *needs you* / *working* / *done*, folder and the current step; a card when one needs you. The tools' hooks run `WinOrbit.exe --agent`, which writes one line to the existing local pipe, so nothing goes online. WinOrbit shows the setup to copy and never edits `~/.claude` itself. (🧪 with live Claude Code sessions in the Claude desktop app: working → done with a green rim on finishing, and a real approval prompt gave "needs you" with an orange rim for the whole wait; also checked from the installed build. In Bypass permissions mode Claude never asks, so it never shows orange. Codex not tried yet.)
2. **Media extras** (Notchify, Dynamic Edge, Halo). 2.1 built shuffle, repeat, the player switcher and the full lyrics view where a click on a line seeks; still open: playback speed, "hide media from these apps" and a wavy progress bar:
   * shuffle, repeat and playback speed (Windows' media session already offers all three);
   * a switcher when several players are open;
   * "hide media from these apps";
   * a full lyrics view where a click on a line seeks there;
   * an optional wavy progress bar.
3. ✅ (2.1) **Copy text from the screen** (Notchify 5.9, Nusa Smart OCR). Freeze the screen, drag a box, and copy the text in it. The same "copy text" works on images in clipboard history. Uses Windows' built-in offline OCR (`Windows.Media.Ocr`). QR codes would need a decoder written from scratch, since no NuGet packages are allowed, so they come later.
4. ✅ (2.1) **Choose and reorder island tabs** (Notchify 5.9, Nusa). A tab that's off isn't built.
5. **Microphone mute shortcut** (NotchPixel Ctrl+Alt+M). A global hotkey for the existing Windows-level mute, with the call pill showing how long the call has run.
6. ✅ (2.1) **Screen recording** (Notchify, BuildNotch). Windows screen capture plus Windows' own H.264 encoder, with system sound and the microphone. The island is already kept out of captures. Large: needs its own design and privacy section.
7. **Stay behind windows** (V-Notch). An option to keep the island on the desktop layer under maximised apps.

Possible, but each needs the owner's decision first:
* ❌ **Phone as remote / files to phone** (NotchPixel PC Deck, Notchify, Smart Notch). Rejected by the owner on 3 Dec 2026 ([DECISIONS.md](DECISIONS.md)). Needs a listener on the local network: off by default, a one-time code in a QR, same Wi-Fi only, and a Windows Firewall prompt. It's the first thing in WinOrbit that other devices could reach, so it needs a security review before any code.
* **Translate** (V-Notch, Halo, Nusa). Needs an online service and goes through the network gate.
* ✅ (2.1) **Game bar** (NotchPixel's game strip). CPU, GPU, RAM and GPU temperature, Ctrl+Alt+P. Shipped without FPS: that needs ETW present events (admin or the Performance Log Users group) or code inside the game.
* **OBS recording pill** (NotchPixel). Uses OBS's own WebSocket on localhost, opt-in.

Not planned:
* **Song recognition.** There's no free official service.
* **Discord call controls.** Discord's RPC needs an approved client.
* **Web drawer.** Needs WebView2, a NuGet package.
* ~~**Taskbar replacement.**~~ Changed 11 Dec 2026: **Taskbar-free mode** (auto-hide plus WinOrbit's own dock) is now the next headline ([FEATURES.md](FEATURES.md)). Other apps' tray icons still can't be shown: that needs undocumented Explorer internals.
* **Verification-code buttons.** Notifications arrive since 2.1, but a button that copies a code out of one is not planned yet: it would mean reading message text for numbers, which needs its own privacy review.

Still open:
1. **Island follows the cursor between monitors** — each display already gets its own island; a "follow the pointer" mode needs a multi-monitor PC to test.
2. ~~**Automatic update check**~~ — built in 2.0 at the owner's request: opt-in, asked once, every 48 hours (see below).
3. **README demo GIF and 1.2/1.3 screenshots.**
4. **Microsoft Store (MSIX)** — the package is ready ([STORE.md](STORE.md)); submitting needs a Partner Center account, which the owner has to open. Store installs are signed by Microsoft, so they skip the SmartScreen warning.
5. Items from Wave 3 above (ARM64, code signing, languages). For signing, the SignPath Foundation offers free certificates to open-source projects; applying is the owner's call. Until then builds stay unsigned.
6. **Display scaling 125 % / 150 %** — the code is per-monitor-DPI aware, but changing the test PC's scaling needs the owner's OK.

2.0 — **released 25 Nov 2026**:
* ✅ **Liquid lens** — Liquid Clear and Liquid Frosted themes (12 built-in themes now): a ps_3_0 shader with a thick rounded rim that bends the backdrop beyond the edge, a prism split and rim light; it flexes with size changes and sweeps light round the rim on open/close (none of that under Reduced Motion). A **Liquid lens** slider in the Glass Editor for any theme.
* ✅ **One widget grid** — four sizes from one 160 px unit and 16 px gaps (Small, Medium, Wide, Large), one 16 px inset for every widget, a Size menu, and new widgets placed at a standard size. Widgets placed earlier keep their size.
* ✅ **Bare widgets** — any widget can drop its glass card and sit on the wallpaper with a soft shadow.
* ✅ **Seventeen clock styles** and a live **Clocks** gallery at the top of the Widgets page (many users would rather have the date and time as a desktop widget than in the island). The desktop-skin styles (Orbit, Hairline, Poster, Label, Week, Heavy, Story) follow setups the owner collected; Orbit and Hairline use **Orbit letters**, WinOrbit's own stroke-drawn capitals (`Widgets/OrbitType.cs`).
* ✅ **Matching pieces** — text-only styles of Now playing (Caption), System (Slashes), Weather (Line), Recycle bin (Label) and Launcher (Icon row), and **Match the clock's lettering**: every widget takes the clock's letters (terminal, condensed, airy or the theme's), so a desktop reads as one design.
* ✅ **One widget design** (`Widgets/WidgetLook.cs`): accent-dot headers in spaced capitals, big light numbers, monospaced data, segmented HUD meters. The owner's bar: generic-looking widgets would push people to competitors. Bare widgets take their text colour from the wallpaper under them.
* ✅ **Island glance** — what the collapsed capsule shows: Clock (as before, the default), System, Status (Wi-Fi/Ethernet, Bluetooth, battery from Windows' events), Eyes (follow the pointer; about 1 % of one core while visible) or Quiet. Sketches and sources are in the owner's private inspiration notes.
* ✅ **More matching pieces** — Battery, Drive space (diamonds), Quote (a daily quote, or your own) and the Now you're listening style of Now playing; a **Music line** that moves with the output level only while music plays.
* ✅ **Desktop sets** — a whole look in one click (clock skin, pieces, theme, glance, liquid glass), five built in, save your own, share and import `.winorbitset` files (private options stripped, imports cleaned and clamped). Applying one keeps the old desktop for Restore previous desktop.
* ✅ **First start** — three steps on Home: pick a look (three sets, live on your wallpaper, or keep the starter widgets), liquid or classic glass on a live sample plus the colour mode, then simple or all settings. The owner asked for this so a new user's first look is a good one.
* ✅ **Liquid glass switch** (Appearance › Glass and the tray menu) and **simple settings**: new installs show the settings most people change, with a note on each page saying how many more are hidden and a button to show them; search still finds everything. Upgrades keep all settings.
* ✅ **Surfaces** — the owner: people may prefer a colour, solid or plain black to glass. Appearance › Glass › Surface (also at the first start) sets the island and widgets to Glass, **Gradient** (new: the accent fading into the look's gradient, mixed into its tint so it stays opaque and readable), Smoked, Solid or Black; Dynamic Island › Material and Widgets › Material set them apart. Live glass moved into simple settings, the first start and the tray.
* ✅ **Opt-in update check** — asked once (Home, or the first start), then at start-up when 48 hours have passed and every 48 hours: the VERSION file through the network gate, not during fullscreen. A new version gets an island card and a Home note whose **Download** opens the installer (or portable zip) URL directly; **Skip this version**. Nothing installs by itself.
* ✅ **Feedback without GitHub** — the owner: most people don't use GitHub. About › Report a bug or share an idea (and the tray): an email draft with the setup summary, an Instagram DM link, or the GitHub forms; the issue templates and README say the same.
* ✅ **Fixed**: the glass in in-app previews (Home, the first-start sample) lost its blurred backdrop, because the glass dropped any backdrop it hadn't sampled itself; so those previews never showed the frost or the lens.
* 🧪 Trial note: a second copy of WinOrbit started beside the running one has its main window fall back to software rendering on the test PC (the same with the last commit), so the first-start liquid sample was checked there only in software mode, where it says it can't show the lens.
* ✅ **Fixed**: on a PC where Windows lists the graphics card as attached to the desktop but no monitor under it, `RenderGuard` thought the screen was off and never ran, so a blank settings window was not rescued, and Live glass used the same check. The screen now counts as showing when the display configuration has an active path to an available monitor (`Native.ShownDisplayTargets`). Not tested: a DisplayPort monitor switched off.

2.1 — **built** (3–7 Dec 2026), committed 11 Dec 2026 on the `liquid-glass` branch, not released yet. Full list in the draft release notes ([.github/release-notes.md](../.github/release-notes.md)):
* ✅ Copy text from screen (Ctrl+Alt+T), screenshots and screen recording (Ctrl+Alt+S), the game bar (Ctrl+Alt+P).
* ✅ Full music view; live activities from scripts and apps ([PIPE-PROTOCOL.md](PIPE-PROTOCOL.md)); AI chat (local model or your own key); AI usage for Claude Code; Windows notifications on the island.
* ✅ Colour palettes (Catppuccin, Nord, Dracula, Tokyo Night, Gruvbox, Rosé Pine, Solarized); the phone-style Control Centre; choose and reorder tabs; open size; two live activities at once; touch physics on switches and sliders; Calm motion.
* ⏸️ **Replacing Windows' own volume and brightness pop-up**: the island already shows its own meter; hiding Windows' flyout would mean reaching into shell windows. Waiting on the owner ([DECISIONS.md](DECISIONS.md)).
* Before release: `/code-review`, `/winorbit-verify` and `/winorbit-release-check` (see [PLAYBOOK.md](PLAYBOOK.md#release-gates)).

Deliberately not planned:
* **Desktop pets** — in the Dyno thread, most replies said it's the first thing they'd turn off. (The 2.0 Eyes glance is opt-in for that reason; Clock stays the default.)
* **An AI chatbot that's on by default or comes with its own account** — still not planned. What was built instead (asked for in the comments): an **opt-in AI tab** that uses a model on your own PC or a service with your own key, costs nothing while it's off, and stores the key in Windows Credential Manager.
* **A built-in Rainmeter engine** — Rainmeter's skin format is large and its plugins are native code; WinOrbit manages a real Rainmeter install instead (read-only file access, documented bangs only).
