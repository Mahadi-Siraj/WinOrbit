# WinOrbit roadmap — the plan, what people want, and what's next

**Start here.** The top of this page is *the plan from here*: where WinOrbit stands, what to do next and in what order, what is waiting on the owner, and the design rules the research taught us. Below it is the history and backlog behind the plan. The tick-box list of every feature is [FEATURES.md](FEATURES.md); reasons for big calls are in [DECISIONS.md](DECISIONS.md); how the work is done is in [PLAYBOOK.md](PLAYBOOK.md).

## The plan from here

Updated 16 December 2026. This is the owner's call: change it here when it changes, and keep it short.

### Where things stand

* **2.0.0 is released** (25 Nov 2026). It's the public version.
* **2.1 is built but not released.** It lives on the `liquid-glass` branch: the 2.1 features (b2267b7), up-to-date guides (0f8b07f), the feature research (3ec21e9) and a code cleanup (4b4c4db). GitHub has everything up to 0f8b07f; the last two commits are only on the owner's PC for now (owner's choice, 16 Dec 2026).
* **Health:** the build has 0 warnings and all 833 tests pass. The cleanup on 16 Dec found the code already lean (about 100 unused lines removed).
* **Open on GitHub:** pull request #6 (Microsoft Store package, not yet test-installed), #5 (Dependabot test-package update), and a new-package request for WinOrbit in microsoft/winget-pkgs.
* **Research:** [research/](research/README.md) answers all 100 topics of the master question list (01–08) and the feature, UI and design inventory (09–14). The owner's private collection of design-inspiration clips is analysed locally; its summary feeds research 11 and 14 §72–73 and the research candidates in FEATURES.md. That material stays on the owner's PC.

### What to do next, in order

1. **Finish the inspiration research** (after 22 Dec 2026). Output: a summary (top findings, competitor table, features ranked, design and motion rules, Music Mode ideas, marketing lessons) and an **ideas checklist** marking each idea done or not done against FEATURES.md. Fold the results into research 11 and 14 and this plan.
2. **Release 2.1 as a beta.**
   * `/code-review` in a fresh session, and fix what it finds.
   * ~~Small known fix: the Music view's volume slider also popped the island's volume meter.~~ Fixed 16 Dec 2026: WinOrbit tags its own change and the island ignores it.
   * **WinOrbit + Claude link** (small to medium): one-click connect, jump-to-Claude buttons and an honest AI chat tab. The full plan is under "What the owner has said they want".
   * Decide the volume pop-up question (recommendation: leave Windows' own pop-up alone).
   * Merge or close Dependabot #5.
   * `/winorbit-verify`, `/winorbit-release-check`, then the owner's OK to push. Release = bump `VERSION`, "New in 2.1" in `.github/release-notes.md`, push to `main`.
   * A short launch video in the agreed calm product-launch style (cards and kinetic type, about 60 s, top 3–5 features).
3. **Trust.** Microsoft Store listing (the owner opens a Partner Center account; test-install the package from #6 first), keep the SignPath application going, make releases tag-only with an approval step, follow up the winget submission.
4. **Reach.** Test on a laptop, on several monitors with mixed scaling, and in a Windows 10 virtual machine. Recruit beta testers and fix what breaks.
5. **Foundations.** Performance budgets with a check that catches regressions, an accessibility pass, safe mode after a crash, and logging instead of silent `catch {}` blocks (started 16 Dec 2026: the 10 that could hide a real fault now log, once per run where they repeat; the rest are clean-up or optional extras).
6. **Next headline: Taskbar-free mode.** One switch that auto-hides Windows' taskbar and turns on WinOrbit's own dock, with the status on the island's glance. The checklist is in [FEATURES.md › Next up](FEATURES.md#next-up).
7. **Music Mode.** Built for 2.1: full screen and window, album-coloured background, edge light, Constellation, Big Word and Lines. Next: prototype Liquid and Orbital lyrics against their conditions ([research 11](research/11-music-mode.md), [14 §69](research/14-feature-decisions-and-inventory.md#69-candidate-signature-features), [§73](research/14-feature-decisions-and-inventory.md#73-the-music-reference-collection)).
8. **Signature features** marked *Build* in [research 14 §69](research/14-feature-decisions-and-inventory.md#69-candidate-signature-features): an activity queue (one main, two side, "+N"), Adaptive Island as visible rules with undo, one-click desktop transformation, a device hub with honest battery data, Visual Focus mode, universal quick actions.
9. **Later.** ARM64 build; translations (top 5–10 languages); island follows the pointer between monitors; media extras (playback speed, hide chosen apps, wavy progress bar); microphone mute shortcut; option to stay behind maximised windows. Possibly a Mac/Linux sister app, which would be its own project.

Every new feature still goes through the [admission test](PLAYBOOK.md#feature-admission-test) and the [scoring card](research/14-feature-decisions-and-inventory.md#74-feature-comparison-framework).

### Waiting on the owner

* When to push `liquid-glass` to GitHub (for now: keep it local).
* Replace Windows' volume and brightness pop-up or not (recommendation: no).
* Open a Microsoft Partner Center account for the Store.
* The SignPath certificate application.
* Changing the test PC's display scaling to 125 % / 150 % for a scaling test.
* Competitor apps that only ship unsigned, closed-source installers (Island, Dynamic Glass) are not installed by Claude; the owner can install them if they should be compared.

### Design rules from the research

Use these for every new screen, and move them into [DESIGN-SYSTEM.md](DESIGN-SYSTEM.md) when they are confirmed there.

* **Motion timing:** small changes 100–150 ms, the island opening 250–300 ms, exits about 200 ms, nothing over 500 ms; springs from `Design/Springs.cs`; everything calm under Reduced Motion.
* **Nested corners:** an inner radius is the outer radius minus the border and padding, never below half the outer radius.
* **One icon family** with one stroke weight; text contrast at least 4.5:1 in every theme, checked automatically.
* **Prove motion with frames:** record each new animation and check the frames before calling it done.
* **Music visuals:** thin lines, few words on screen, one bright word, one accent colour taken from the album art, slow drift, a composition that still looks good when paused, dark scenes by default.
* **Never generic:** the owner's bar is unique, stylish and polished, checked in dark and light themes.

### What the research says

Two bodies of research feed this plan. The details and sources are in [research/](research/README.md) and in the owner's local inspiration notes; this is the part that changes what we do.

**From the answered research questions (research 01–14)**

* **Priorities when goals clash:** safety and privacy, then reliability, then not getting in the way, then looks, then lightness, then feature count ([PLAYBOOK](PLAYBOOK.md#priority-order)).
* **The real bottleneck is testing on real hardware** (laptops, several monitors, Windows 10), not writing code. That's why "Reach" comes before most new features.
* **Trust route:** Microsoft Store (free, Microsoft signs it) plus SignPath for the GitHub builds. Releasing on every `VERSION` push is too loose: move to tags with an approval step.
* **Signature features** with a verdict and a condition each are in [14 §69](research/14-feature-decisions-and-inventory.md#69-candidate-signature-features); the full candidate list, grouped by area, is under *Research candidates* in [FEATURES.md](FEATURES.md#research-candidates-15-dec-2026).
* **Music Mode as one engine:** album-derived atmosphere + liquid colour + constellation or line lyrics + glass, with presets. Lyrics seen *through* the island's refractive lens is something no rival has ([14 §73](research/14-feature-decisions-and-inventory.md#73-the-music-reference-collection)).
* **Existing features to keep, redesign, merge or remove** are reviewed in [14 §68](research/14-feature-decisions-and-inventory.md#68-existing-features-keep-redesign-merge-or-remove).

**From the owner's saved design inspiration (final summary, 22 Dec 2026)**

* **Coverage:** 359 saved clips and posts, every one with a record (three are no longer available and could not be read). Nothing was set aside as unusable: edits and mock-ups count as targets for motion, glass and launch-video style.
* **Strongest pattern (every group of clips):** "is it free?" and "is it safe / how much RAM?" are the first questions under rival apps. Lyrics and music looks are the hottest area, ahead of plain widgets. A coding-agent island and measured, honest performance numbers are still open niches.
* **Look and motion targets:** dot-matrix and tick-mark meters, thick bright glass rims with a soft inner shadow, one accent per theme, the island opening as one continuous move, and toasts that leave faster than they arrive. Promo edits: show the island in the first second, burn in short captions that work muted, real captures, one calm sound bed.

* **What keeps coming up** (most often first): theme and colour, glass and refraction, motion and springs, live activities and notifications, measured RAM and CPU shown openly, lyrics, music views, wallpaper-aware looks, screenshots and recording, trust and signing, sound, widgets, clipboard and shelf, glow.
* **What viewers ask rivals most:** where to download it, is it free, how to set it up, does it work on Windows 10, Mac or Linux versions, source code, RAM use, is it safe or signed. WinOrbit's pages and videos should answer all of these on the first screen.
* **Marked "build it":**
  * hover opens only after a short pause (about 0.15–0.25 s), plus a click-only option and a per-edge hover switch;
  * clipboard: spot one-time codes, skip data apps mark as private, pinned items, search;
  * springs that keep their speed when interrupted, and a rubber-band pull past the island's limits;
  * cheap utility tabs first: colour picker, calculator, QR;
  * agent cards: done, needs permission and error states, allow and deny buttons, an "open terminal" button, a phase line and a progress bar in the pill;
  * the music card tints to the album colour in about 0.3 s;
  * the shelf catches each new screenshot as a card for a few seconds, then parks it;
  * shadows tinted by the wallpaper and album art; smooth (squircle) corners shared by the island, widgets and lens;
  * themes built in OKLCH with a test that keeps accents equally bright; a motion-token file checked by tests; a `NestedRadius` helper and a debug overlay that draws it.
* **Look into first:** a radial launcher, per-app volume in the island, a glowing glass-orb shader (with its CPU cost checked), a local voice assistant for the AI tab, OBS and stream features, replying to messages from the island, and the closest free rivals (DynamicWin, Tepi, Dynamic Ledge, MacDock, Notchify).
* **Promo lessons:** show the real app with real numbers, put "free, no account" on screen, answer RAM and signing up front, use a clickable island preview on the website, and use short pill captions. The owner also noticed rivals use voice-over and sound effects in their edits.

### What the owner has said they want

Collected from the owner's messages and notes, so nothing gets forgotten. Each still goes through the admission test.

* **The main idea (never lose this):** light, and the only app you need to make the desktop look aesthetic and cool, while keeping everything private. WinOrbit should be the first and only top choice for customising Windows.
* The owner's private inspiration folder (desktop setups, competitor captures, clips; never committed) holds about 250 reference images and videos. The widget ideas from it shipped in 2.0; the rest of the images still need a pass for Music Mode, glow and theme-switch ideas.
* **Simpler, friendlier settings and UI (owner, 16 Dec 2026):** the settings feel "like a plane's cockpit": too many functions and buttons at once. Wanted:
  * **Basic and Advanced** settings: Basic shows the few things most people change; Advanced holds the rest.
  * **Collapsible sections**, so a page opens calm.
  * **Grouped settings with one master switch**: related options (for example all live activities) fold into one row with a single on/off switch, and open into the individual options only when wanted.
  * **Before and after previews**, so you see what a setting will change before you commit, and a visible difference after.
  * **Warnings and confirmations** that say what will happen, mark "not recommended" choices, and ask before anything big.
  * Pictures and live previews for visual choices, and more ideas in the same spirit.

  A major redesign, after the inspiration research; "it has so much potential".
* **Music Mode effects:** more than one visual style, glow, liquid and "living" glass.
* A **satisfying effect when switching themes**.
* **Cursor effects** and **emoji** touches, kept tasteful and optional.
* **Live widgets** and live activities "taken to the next level".
* **Bloom and glow** on the island.
* A **running ideas checklist** with done / not done for every idea (comes with the 22 Dec summary).
* **Test the many other island apps** against WinOrbit (only signed or open-source ones are installed by Claude).
* **Better launch videos:** consider voice-over and sound effects; reach the right audience; a new Short before each release.
* **Use helpful tools, skills and plugins** if they raise quality, after checking each one is safe (no unvetted installs).
* **Translations** later (top 5–10 languages), and possibly a **Mac/Linux sister app**.
* **WinOrbit + Claude link (owner, 16 Dec 2026; planned, build after 22 Dec).** The owner asked to sign in to WinOrbit's AI chat with their Claude account. **Not allowed:** Anthropic's Agent SDK docs say third-party developers may not "offer claude.ai login or rate limits" without prior approval; apps use API keys. So WinOrbit never uses the owner's Pro/Max plan and never routes its chat through Claude Code. What already exists: the Coding agents tab (Claude Code hooks report working / needs you / done; the island pops a card when Claude needs you and a peek when it finishes) and the AI usage tab. The plan makes that link easy and more useful:
  1. **One-click connect.** Replace "Copy setup" with *Connect Claude Code*: a confirmation pop-up shows exactly what will be added to `%USERPROFILE%\.claude\settings.json`, WinOrbit keeps a backup, adds its six async hooks next to the user's own (never replacing or duplicating them), and shows "Connected". *Disconnect* removes only WinOrbit's hooks. A merge function with unit tests: keeps other hooks and settings, runs twice without duplicates, refuses a file it can't parse (says so, changes nothing).
  2. **Jump to Claude.** Each agent row and the "needs you" card get an *Open* button: the Claude app if it is installed, otherwise a terminal in the session's folder. Check the Claude app's launch method (URI or app ID) in its docs before building; hide the button when nothing suitable is found.
  3. **AI chat tab honesty.** An *Open Claude* button and one plain line: "WinOrbit can't use your Claude plan (Anthropic's rule). Chat here uses your own API key, or open Claude." The API-key chat stays as it is.
  4. **Phone alerts** stay with Claude's own apps (Remote Control and the mobile app already notify); WinOrbit adds no network access for this.
  * Checks: unit tests for the merge and the button logic; a real run on a copy of the settings file (the owner's real file is backed up first and restored); `/winorbit-ui-check` dark and light; USER-GUIDE, PRIVACY (WinOrbit writes to Claude's settings file only when you press Connect) and FEATURES updated.
* Rejected so far: phone-to-PC file transfer by QR, heavy phonk-style edits, desktop pets on by default.

## Backlog and history

The sections below are the record behind the plan, first written 17 November 2026. Based on: Reddit threads about Windows Dynamic Island apps (NabyScape, Notchify, Dyno, Dynamic Edge, BuildNotch and the Windhawk island mod), Windows Central, MakeUseOf and Windows Forum coverage of those apps, and 2026 "best Windows customisation tools" round-ups.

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
