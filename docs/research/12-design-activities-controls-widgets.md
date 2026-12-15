# Parts VII–XI: design system, settings, onboarding, live activities, Control Centre, widgets, media

Answers to topics 30–49 of the Feature, UI/UX & Design Research Inventory (15 December 2026). Labels are explained in [README.md](README.md). The colour, type and token rules already adopted are in [DESIGN-SYSTEM.md](../DESIGN-SYSTEM.md) and [03 §20–23](03-design-and-music.md#20-what-makes-software-feel-premium); this file answers the new questions.

---

## 30. A premium design system

* **Language (30.01–30.03).** An original combination: **Fluent's structure** (spacing, controls, keyboard behaviour, system icons: things Windows users already know) with **WinOrbit's own material and motion** (lens glass, droplets, condensing content). Following Apple's HIG would make it an imitation; following Fluent alone would make it look like Settings.
* **Universal principles:** one primary thing per surface; motion explains change; colour is for meaning, not decoration; every state is designed (empty, loading, error); no element without a job.
* **Spacing (30.04, 30.07–30.09).** A 4 ep base grid with the steps 4, 8, 12, 16, 24, 32, 48. Inside a card 16 ep; between cards 12 ep; page margins 24–32 ep. Cramped interfaces come from inconsistent gaps more than small ones. Professional spacing = related items closer than unrelated items, always.
* **Corner radii (30.05–30.06).** Proportional family: small controls 6 ep, buttons and inputs 8 ep, cards 12 ep, panels 16 ep, widgets 20 ep, island = height/2. **Nested radii rule:** inner radius = outer radius − padding (prevents the "bubbly" look of nested rounded boxes).
* **Cards vs open layouts (30.10–30.13).** Open layouts in Settings (sections separated by space and a heading), cards only for things that are *objects* (a widget, a preset, a device). Nested cards: remove them; they are the most common "AI-generated app" tell. Separators: replace with space where possible; keep 1 ep hairlines only in long lists. Borders: only on glass (rim) and focus rings.
* **Elevation, sizes, alignment, states (30.14–30.17).** Three elevation steps (base, raised, overlay) as colours, not shadows, in Settings. Controls: 32 ep height (36 ep with touch). Icons left of text, 8 ep gap, text baseline-aligned. Every interactive component has rest, hover, pressed, selected, disabled and focus states defined once in the theme.
* **Personality vs consistency (30.18–30.20).** Shared motion and material everywhere; personality only in content areas (clock lettering, Music Mode presets, characters).
* **What looks generic (30.21–30.24) [Challenge].** Purple-blue gradients on everything, emoji icons, nested rounded cards, centered hero text with a gradient, glowing buttons, inconsistent icon sets, "dashboard" grids of equal tiles. In WinOrbit, the places most at risk: long Settings pages with stacked cards, and tiles that all look equally important. What brands refine that amateurs miss: optical alignment, tabular numbers, consistent truncation, empty states, motion timing, keyboard focus, and copy written in one voice.
* **Foundation for everything (30.25).** Yes. [DESIGN-SYSTEM.md](../DESIGN-SYSTEM.md) is the contract; add the spacing/radius scales above to it once adopted.

## 31. Typography

* **Typeface (31.01–31.03).** **Segoe UI Variable** for interface text (system font, every weight, variable optical sizes, free, already on Windows 11; on Windows 10 fall back to Segoe UI). Headings use the same family at Semibold; a second family only for decorative lettering (clocks, Music Mode).
* **Numbers (31.04, 31.16).** Tabular (fixed-width) digits for anything that updates (clock, timers, percentages) so they don't jitter. Not a monospace font. System metrics: large number + small unit.
* **Music and clocks (31.05–31.06, 31.17).** Music Mode and clocks may use WinOrbit's lettering styles (HUD, Terminal, Condensed, Airy). A branded clock lettering is a good idea: **Orbit letters** exist; refine one as the signature.
* **Weights and readability (31.07–31.08) [B: WCAG].** Light weights only at ≥ 24 ep. Below that, Regular minimum, and Semibold for anything on glass, which lowers contrast.
* **Uppercase and tracking (31.09–31.10).** Uppercase only for tiny section labels (11–12 ep, +6–8 % tracking). Never for buttons or sentences.
* **Hierarchy (31.11).** Five sizes only: 12 caption, 14 body, 16 subtitle, 20 title, 28 display (plus decorative clock sizes).
* **Alignment, overflow, marquee (31.12–31.15).** Left-aligned except centred glance text. Long titles: truncate with an ellipsis in lists; in the island, a marquee that scrolls once after a 1.5 s pause and stops at the start. Reduced Motion: truncate only.
* **Custom fonts (31.18–31.19).** Allow a custom font for clocks and Music Mode only. Not for the whole app: it breaks layouts and icon alignment.
* **Sophisticated vs amateur (31.20–31.21).** Sophisticated: one family, two weights, generous line height (1.4 body), real hierarchy by size and weight. Amateur: several fonts, all-caps everywhere, centered paragraphs, thin text on glass, emoji as icons.
* **Readability without losing style (31.22).** Style lives in decorative text; information text is plain and high contrast.

## 32. Icons

* **One family (32.01–32.06).** **Segoe Fluent Icons** (already used, falling back to MDL2) for system and controls: consistent stroke, familiar to Windows users. Design original icons only for WinOrbit-specific things (island, shelf, Music Mode, agents), drawn to Fluent's grid and stroke so they sit together.
* **Outline → filled (32.03–32.04).** Outline at rest, filled when active (Fluent has paired glyphs for most icons).
* **Colour (32.07–32.08).** Icons in the text colour; accent only for "on" states. Keep Windows' status conventions (Wi-Fi bars, battery shape, speaker waves).
* **Labels and tooltips (32.09–32.12).** Primary actions get labels; secondary actions icon-only with a tooltip after 500 ms; tooltips use the solid overlay surface (glass tooltips over glass are unreadable).
* **Animated icons (32.13–32.16, 32.19).** Yes for state changes: Wi-Fi bars fill by strength, battery shows the real level, the equaliser moves during playback. A small set of animated glyphs (play/pause, mute, check, Wi-Fi connecting) could become a recognisable language.
* **Errors (32.17).** A distinct error glyph plus text, never colour alone [B: WCAG 1.4.1].
* **Audit (32.18).** Run `/winorbit-ui-check` and list any icon not from Segoe Fluent Icons or drawn at a different stroke weight. Not done in this round.
* **Understandable but not generic (32.20).** Familiar shapes, WinOrbit's motion.

## 33. Themes and colour

* **Thirteen themes (33.01–33.04) [Challenge].** Too many look alike. Curate to **6–8 themes in families**, and let the 7 palettes (Catppuccin, Nord, …) cover the "colour scheme" need separately.
* **Families (33.05–33.12):** Minimal (light + dark), Midnight (cinematic dark), Mono (black/white), Soft (pastel), Neon (one, restrained), Productive (neutral, high contrast). Retro: no (it's a Music Mode preset idea).
* **Seasonal (33.13).** Optional seasonal *accents* (snow on the island in winter, like Island's New Year page): fun, cheap, opt-in.
* **Motion per theme (33.14).** No: motion belongs to the feel setting.
* **Light and dark (33.15–33.16).** Design each separately and screenshot both (owner's dark preference is a known risk, [14 §75](14-feature-decisions-and-inventory.md#75-challenging-the-owners-own-decisions)). Dark surfaces: #121417-style near-black with lighter elevation steps; pure #000 only in the Black surface.
* **Accents (33.17–33.18).** Sparingly: selected tab, switches, sliders, focus ring. Inactive controls desaturated.
* **Editor, warnings, accessibility (33.19–33.22).** The Liquid Glass Editor is the theme editor; add a live contrast check that warns under 4.5:1 and offers a fix.
* **Sync and automation (33.23–33.25).** Follow Windows light/dark by default; time-of-day and profile-based switching as options.
* **Per-surface appearance (33.26).** Island and widgets may differ; Settings follows Windows (solid, readable).
* **Sharing (33.27).** Already shareable as files; keep it.
* **Marketing theme and identity (33.28–33.30).** One flagship look in every screenshot: **Clear glass on a dark, detailed wallpaper, neutral rim, album colour bleeding in**. Recognisable without a logo through the lens rim and the droplet split.

## 34. Settings

* **Premium enough? (34.01) [Inference].** Not yet: it's thorough but dense. It is the first window new users see, so it shapes the impression more than the island.
* **Look (34.02–34.04).** A native-feeling Windows app: Mica-style or solid background, Fluent controls, persistent left sidebar. Not liquid glass (readability first); glass appears only in *previews*.
* **Organise by intention (34.05–34.08).** Sidebar: **Home · Island · Look · Music · Desktop (widgets, clocks, sets) · Controls & shortcuts · Activities & notifications · Privacy · Advanced · About**. Related settings on one page.
* **Home (34.09–34.12).** Current state (island preview, active profile, what's on), three curated desktop sets with live previews, two or three relevant suggestions ("You use Spotify: turn on lyrics?").
* **Simple vs expert (34.13–34.16).** Keep "Simple settings" but make it a genuinely different, shorter page set, not hidden switches. Advanced controls open in popovers or an "Advanced" expander at the bottom of each page.
* **Live preview, undo, compare (34.17–34.20).** Every appearance page has a live island/widget preview that updates instantly; Ctrl+Z undoes the last appearance change; "hold to compare" shows before/after.
* **Text (34.21–34.24).** One-line descriptions in plain words; a small illustration for complex settings (lens strength, rim); dependent settings appear when their parent is turned on; unavailable settings say why ("Needs Windows 11").
* **Search and keyboard (34.25–34.26).** Search jumps to and highlights the setting; Ctrl+F focuses search; Esc closes.
* **Animation (34.27).** A short open/close (fade + 8 ep rise, 200 ms).
* **Too complicated? (34.28).** For a first-time user, yes. Onboarding + Home + curated sets fix most of it.
* **Enjoyable, like designing a desktop (34.29–34.30).** Make the Desktop page a *canvas*: drag widgets on a scaled screen preview, pick a set, see it applied.

## 35. First launch and onboarding

* **First 10 seconds (35.01–35.04, 35.20–35.22).** The island appears first, with a short "hello" expansion showing what it does (time → music card demo → shrink). Then a small welcome window, not the full Settings.
* **Three questions at most (35.07–35.13):** (1) pick a look (3 visual cards); (2) what do you mostly do (music / work / gaming / everything), which sets defaults and a profile; (3) optional features that go online (weather, lyrics, update check), each with one line saying what is sent where. Performance and animation questions: no (defaults are good; ask later if needed).
* **Skippable and replayable (35.14, 35.19).** "Skip" on every screen; replay from About.
* **Interactive, not text (35.15–35.16).** Each step lets you *try* it ("hover the island", "press Alt+Space"). Shortcuts shown as a single card, not a list.
* **Gradual discovery (35.17–35.18).** Contextual tips once each: first time music plays ("Double-click the art for Music Mode"), first file drag, first fullscreen game.
* **First-launch mistakes that cause uninstalls (35.21) [C: competitor test].** Onboarding in the wrong language, a sponsored or affiliate button, a consent hidden in a Continue button, covering browser tabs, high RAM in Task Manager, SmartScreen with no explanation (documented in the [FAQ](../FAQ.md)). WinOrbit already avoids most; the SmartScreen warning remains until code signing.

## 36. Existing live activities

* **Useful vs noisy (36.01–36.03) [Inference].** Most useful: media, charging/low battery, Bluetooth with battery, USB/storage, timers, screenshots, downloads, agents. Duplicates Windows: volume/brightness (Windows shows its own flyout too), dark/light mode changes. Possibly too frequent: Caps/Num Lock for fast typists, Wi-Fi flaps on weak networks.
* **Lock keys (36.04).** Caps Lock on by default (it prevents password mistakes); Num and Scroll Lock off by default.
* **Detail per activity (36.05–36.12).**

| Activity | Show |
|---|---|
| Wi-Fi | Network name + signal bars; quality text only when poor |
| Ethernet | "Connected" + speed (1 Gbps) when Windows reports it |
| Bluetooth | Device type icon + name + battery when available |
| USB | Device name; for storage, free space |
| Charging | Percentage + time to full where Windows provides it (not on all PCs) |

* **Escalation (36.13).** Low battery at 20 % (card), 10 % (card, stays 6 s), 5 % (stays until dismissed).
* **Volume and brightness distinctions (36.14–36.15).** Show the device/monitor name when more than one exists.
* **Theme and night light (36.16–36.17).** Theme-change cards off by default; night light card shows on/off only (strength isn't reliably readable: it's in an undocumented registry blob).
* **Keyboard language (36.18).** Two-letter code (EN, AR, RU) plus the full name on hover. No flags: languages aren't countries.
* **Control and preview (36.19–36.21).** Per-activity on/off and duration (Short/Normal/Long); a preview button for each (Settings › Dynamic Island › Preview exists); compact and expanded forms for activities with actions.
* **Cohesion (36.22).** The category motion/colour system in [10 §13](10-island-motion-and-glass.md#13-activity-specific-animations).

## 37. New live activities

| Activity (question) | Reliable data? | Verdict |
|---|---|---|
| File copy / extraction progress (37.01–37.02) | No public API for Explorer's copy dialog | No; only WinOrbit's own operations (shelf zip) |
| Installer progress (37.03) | No | No |
| Game downloads (37.04) | Only where the launcher exposes it; Steam exposes some state in local files | Research; read-only, local files only |
| Windows Update (37.05) | Partial (Windows Update Agent API: pending/installing state) | Maybe: "Restart needed" card is valuable |
| Recording / screen sharing (37.06–37.07) | WinOrbit's own recorder yes; other apps' sharing: privacy dots catch camera/mic only | Own recorder: yes (pill). OBS: via its local WebSocket, opt-in idea |
| Mic mute (37.08) | Yes (Core Audio) | **Yes**, planned with a shortcut |
| Webcam use (37.09) | Yes (privacy dots) | Exists; make the camera dot more visible |
| VPN (37.10) | Yes (network interfaces of type VPN/PPP, or adapters) | **Yes**: "VPN connected" card, name only. No IP lookups (would need a network request) |
| Network outage (37.11) | Yes (NetworkInformation events) | **Yes**: "No internet" card |
| High network use (37.12) | Measurable, but noisy | No by default |
| Storage warnings (37.13) | Yes | **Yes**: below 10 % free on the system drive |
| CPU/GPU temperature (37.14) | Not reliably without a driver or admin | No |
| Controllers + battery (37.15–37.16) | Xbox controllers via `Windows.Gaming.Input` battery report | **Yes** |
| Mouse/keyboard/headphone battery (37.17–37.18) | Bluetooth LE battery service: yes; classic Bluetooth: no documented API | **Yes for BLE**, clearly labelled when unavailable |
| Printer jobs (37.19) | Possible via print spooler APIs | Low value; no |
| Backup progress (37.20) | No common API | No |
| Alarms, app timers, reminders, meetings (37.21–37.24) | Own timers/reminders and `.ics` events: yes; Windows Clock alarms: no API | Own: yes (exists) |
| Clipboard confirmation (37.25) | Yes | Optional, off by default |
| Builds, tests, AI generation (37.26–37.27) | Yes through the pipe | Exists (pipe v2 activities); provide ready-made scripts for `dotnet test`, npm, Claude Code |
| Phone notifications (37.28) | Phone Link is closed; no API | No |

* **Interruptions (37.30).** Network-use spikes, printer jobs, every Wi-Fi change.
* **No good Windows representation (37.31).** "What is keeping my PC awake / why won't it sleep" and "something is recording my screen". Neither has a clean public API; park.
* **Exclusive WinOrbit activity (37.32).** **Agent waiting for you** (exists) and **"Focus ends in 5 min"** with the next calendar event next to it.

## 38. Several activities at once

* **Model (38.01–38.07) [B: Apple HIG uses one primary + minimal secondaries].** One primary activity in the capsule; up to **two** side bubbles (the existing `Island.TwoActivities`); everything else waits in a queue shown as a count ("+2").
* **Priority (38.02–38.04, 38.17–38.18).** Default order: call > urgent alerts (battery 5 %, agent waiting) > timers ending > media > progress activities > informational cards. Charging and other brief cards *overlay* music for 3 s and then return to it; they don't replace it. Users can drag to reorder priority categories; profiles may override (Focus raises timers, lowers media).
* **Merging (38.08–38.09).** Duplicates merge (same app + same title → counter); related events merge into one card ("3 files downloaded").
* **Switching (38.10–38.14, 38.24).** Scroll over the capsule cycles activities; hover a side bubble to peek; click it to make it primary. Swipe (touch) does the same. This is the most natural set: scroll = browse, click = choose.
* **Visual connection (38.15–38.16).** Bubbles sit beside the capsule, connected by the liquid neck only while splitting or merging. Orbiting bubbles: test once; likely too busy.
* **History, badges, sticky (38.19–38.22).** Expired activities go to the Notifications tab history (local, opt-in); a small dot badge for missed ones; urgent items stay until dismissed; ordinary ones always auto-hide.
* **No chaos (38.23).** One primary, two secondaries, a count, and the rule that nothing animates while the user's pointer is on the island.

## 39. Notification Centre and history

* **Own centre? (39.01, 39.17–39.18).** A light one: the 2.1 Notifications tab (opt-in) plus island history. Don't rebuild Windows' Notification Centre; be better at *glancing and grouping*.
* **Windows notifications (39.02) [B: Microsoft Learn].** Reading other apps' notifications uses `UserNotificationListener`, which needs explicit user permission and is documented for apps with the notification-listener capability. WinOrbit's 2.1 support is opt-in; the README already marks it ⚠️ (polling). Packaging through the Store would give it package identity and the proper capability. Verify behaviour on the MSIX build.
* **Grouping, search, actions (39.03–39.08).** Group by app, newest first; search: yes, local; quick actions: only those the notification itself provides (WinOrbit can't invent "Reply" for apps that don't expose it).
* **Privacy (39.09–39.11, 39.14).** Hide notification text while screen sharing or presenting (show only the app name); respect Windows' "hide content on lock screen" setting; history stays local.
* **Muting and silencing (39.12–39.13).** Per-app mute; "Quiet for 1 hour" from the island's right-click menu.
* **Defaults (39.15–39.16).** History off by default; when on, keep 24 h (options: 1 h, 24 h, 7 days).

## 40. Control Centre

* **Layout (40.01–40.04, 40.20).** Keep the phone-style layout (2.1) but make tiles **two sizes**: wide tiles for the most-used (Wi-Fi, Bluetooth, Audio output, Focus), small tiles for the rest. Volume and brightness sliders always visible. A compact layout for small screens.
* **Media (40.06).** A one-line now-playing row at the top: yes.
* **Customise (40.07–40.10).** Rearrange, remove, add from a catalogue (edit mode with jiggle-free drag). No automatic reordering by usage (muscle memory matters more).
* **Behaviour (40.11–40.13).** Click = primary action; the small chevron (or right-click) = details (network list, device list). Never hide the primary action behind a menu.
* **Real toggle vs shortcut (40.14) [Measured, see [05 §49](05-features-and-compatibility.md#49-control-centre-and-windows-system-controls)].** Tiles that only open Windows Settings get a small "↗" arrow so users know.
* **States (40.15–40.19).** Active = filled accent; inactive = subtle surface (no outline); state changes animate the icon; one material for all tiles; a single accent colour (per-tile colours look like a toy).
* **Direct access and hotkey (40.21–40.23).** Open from the island (right side), from the dock (Taskbar-free mode), and with a hotkey (Win+A is Windows'; suggest Ctrl+Alt+A, which Island also uses for its AI chat, so make it rebindable).
* **Better than Quick Settings (40.24–40.25).** Yes in three ways Windows lacks: per-app volume in the same panel, one-click output switching, and Bluetooth battery levels.

## 41. New quick controls

| Control (question) | Verdict |
|---|---|
| Audio output selector (41.01) | Exists |
| Microphone input selector (41.02) | **Yes** (same undocumented `IPolicyConfig` route as output, already used) |
| App mixer (41.03) | Exists |
| Monitor switching / projection mode (41.04) | **Yes**: opens Windows' Project panel (Win+P) |
| Per-monitor brightness (41.05) | **Yes**: DDC/CI for external, WMI for laptops (exists in part) |
| Refresh rate, HDR, rotation (41.06–41.08) | Refresh rate and rotation: possible via display APIs, but risky to get wrong; open Settings instead. HDR: open Settings |
| Power plan / Energy Saver (41.09–41.10) | Energy Saver tile: yes; power plans: Windows 11 hides them; no |
| VPN (41.11) | Toggle Windows' built-in VPN connections only (rasdial); third-party VPN apps: open the app |
| Bluetooth devices, reconnect (41.12–41.13) | **Yes**: list paired audio devices, one click to connect (Windows' audio device connect) |
| Network selector (41.14) | **Yes** (Wi-Fi list) |
| Mic mute, camera privacy (41.15–41.16) | Mic mute yes; camera: show who uses it, link to Settings |
| Focus/Do Not Disturb (41.17) | Exists (Focus); hook Windows' DND where documented |
| Screen recording, screenshots (41.18–41.19) | Exist (2.1) |
| Calculator, timer (41.20–41.21) | In the launcher; a timer tile: yes |
| Lock, display off, power (41.22–41.24) | Lock and display off: yes; shutdown/restart/sleep: yes with **press twice** confirmation |
| Wallpaper, theme, Music Mode, widgets, profiles (41.25–41.29) | Theme (dark/light) and Music Mode and widgets show/hide: yes; profile switcher: yes; wallpaper switching: through desktop sets |
| Leave to Windows (41.30) | Display settings, network adapters, power plans, accessibility toggles, accounts |

## 42. Volume, brightness and media flyouts

**Still the owner's decision ([FEATURES › Waiting on the owner](../FEATURES.md#waiting-on-the-owner)).** The research answer is unchanged: **don't replace Windows' flyout.** Hiding it needs either undocumented tricks or hooking Explorer; it breaks on Windows updates; and FluentFlyout (5,000 stars) shows it's a full product on its own.

* **What to do instead (42.02–42.09).** Keep the island's volume activity as a *companion*: a slim pill with a horizontal bar, the output device name when there is more than one device, a mute animation (the bar collapses to a slash), and scroll-on-island to adjust. Per-app activity (which apps are playing) in the expanded mixer, with tiny level meters.
* **Device battery (42.10).** Yes, beside the device name when BLE reports it.
* **Brightness (42.11–42.13).** Monitor name when there are several; a light "glow" icon that brightens with the level; per-monitor sliders grouped.
* **Media keys (42.14–42.16).** Media keys show the track with art (exists); play/pause icons morph; animations start from the key press, not from the player's delayed update.
* **Minimal mode, duplication (42.17–42.19).** An option to show *nothing* on volume changes (for people who keep Windows' flyout).
* **Better everyday adjustments (42.20).** Scroll over the island = volume, Shift+scroll = brightness, Ctrl+scroll = current app's volume. Fast, discoverable through a tooltip, and nothing Windows offers.

## 43. Widgets

* **What kind of widgets (43.01–43.05).** Smartphone-style: a grid, fixed sizes, glanceable, tappable for more. Both card and bare looks (exists).
* **Sizes (43.06–43.08).** Four sizes (S/M/W/L) are enough. Allow special aspect ratios only for clocks (a wide 4×1 strip) and Music line.
* **Grid and grouping (43.09–43.13).** One internal spacing system (exists: 160 ep unit, 16 ep gap). Snap to the grid and to neighbours; group-move by selecting several in edit mode; no intentional overlap.
* **Look (43.14–43.17).** Per-widget transparency: no (consistency); one widget opacity setting. Widgets follow the island's material by default; individual themes: no. Hover: a subtle lift.
* **Interaction (43.18–43.22).** Click a widget = its detailed panel (e.g. weather → forecast), opening from the widget with the same spring. Interactive controls on music, timer, notes, to-do; decorative "locked" mode.
* **Fullscreen and z-order (43.23–43.24).** Hide behind fullscreen apps (they live on the desktop); never above apps except the clock in "always on top" (optional).
* **Editing (43.25–43.27).** A dedicated **edit mode** (right-click → Edit widgets): grid shows, widgets wiggle-free draggable, + button opens the gallery; outside it, widgets are locked.
* **Profiles and displays (43.28–43.29).** Layouts per desktop set; when a monitor disconnects, widgets move to the primary monitor in the same relative position and return when it reconnects.
* **A real Rainmeter alternative (43.30).** Rainmeter wins on infinite freedom; WinOrbit should win on *quality without effort*: beautiful defaults, live gallery, drag-and-drop, sets that apply in one click, no config files. The Rainmeter manager stays for people who want both.

## 44. Clocks

* **Seventeen styles (44.01–44.03) [Challenge].** Seventeen is more than needed; curate to **8–10 distinct** ones and move the rest to an "More styles" section. Keep: Large minimal, Analogue, Flip, Digital (LED), Editorial (poster), Orbit (signature), Stacked day ("SATURDAY"), Word clock. Merge near-duplicates (variants that differ only by font weight).
* **New styles (44.04–44.12).** Editorial poster and orbital clocks are the ones customisers screenshot; a liquid clock (digits made of the lens) would be WinOrbit's own.
* **Digit animation (44.13–44.14).** Digits morph or roll per style (flip flips, LED fades segments, minimal cross-fades). Reduced Motion: instant.
* **Extras (44.15–44.20).** Music reaction: subtle, optional; colour by time of day: yes; greeting: yes ("Good evening"), optional; next event, weather, prayer time as a small secondary line: yes, one at a time.
* **Customisation (44.21–44.24).** Size, alignment, spacing: yes; arbitrary arrangements: no (that's a typography editor); seconds: per clock; glass and bare: yes for all.
* **An iconic clock (44.25).** The **Orbit** clock (hours on an orbit, minutes as a moving moon) refined and used in the brand.

## 45. New widgets

Selection criteria: daily utility, works offline, cheap, not already a Windows widget.

| Widget (question) | Verdict |
|---|---|
| Music visualiser, lyrics, album art (45.01–45.04) | Lyrics widget **yes** (a single-line lyric strip is a hit in reels); album art widget yes (simple); constellation desktop widget later (shares Music Mode's engine) |
| Audio mixer (45.05) | Maybe (the island already has it) |
| Device battery / device status (45.06–45.07) | **Yes**: one Devices widget |
| Network, downloads, GPU, gaming performance (45.08–45.11) | Network: maybe; GPU: in the System widget; downloads: no (no data); gaming: no (game bar) |
| App usage / screen time (45.12–45.13) | Maybe, opt-in, local only; risk of feeling like surveillance |
| Study session, habits, daily progress, exam/deadline countdown, timetable, agenda, reminders (45.14–45.21) | **Countdown** (exam/deadline) **yes**; **Agenda** yes; **Day progress** (like rajsriv's month dots) **yes**; timetable maybe; habits no (a separate app's job) |
| Sticky notes, photo frame, gallery (45.22–45.24) | Sticky notes yes (styles); photo frame yes (local folder, slow rotation) |
| Moon phase, sunrise/sunset, prayer times (45.25–45.27) | All computable offline: **yes**, cheap |
| Live radio (45.28) | No (decided: [DECISIONS](../DECISIONS.md)) |
| AI usage, coding project, GitHub activity (45.29–45.31) | AI usage: yes (data exists); coding project status: through the pipe; GitHub: needs network + token, later and opt-in |
| Clipboard, recent files, bookmarks, shortcuts, custom text (45.32–45.36) | Shortcuts **yes**; custom text yes; recent files maybe; clipboard no (privacy on the desktop); bookmarks no |
| Progress rings, decorative ambient (45.37–45.38) | Rings as a style option; one or two decorative widgets (a slow gradient orb) |
| **Most everyday value (45.39)** | Agenda, countdown, devices, shortcuts, lyrics strip, day progress |
| **Most distinctive (45.41)** | Lyrics strip, Orbit clock, constellation widget |

## 46. Desktop sets

* **Scope (46.01–46.08).** A set configures *the whole look*: wallpaper suggestion (not shipped images, unless made by WinOrbit), widget arrangement, island shape and material, theme, motion feel, Music Mode preset, clock. It never changes functional settings (privacy, shortcuts).
* **Which sets (46.09–46.18).** Six with distinct identities: **Minimal Pro**, **Late Night** (cinematic), **Terminal** (green-on-black HUD lettering), **Mono Luxe**, **Soft Ambient**, **Music Desk**. Anime and cyberpunk are wallpaper choices on top of these.
* **Adaptation and editing (46.19–46.20).** Sets regenerate accents from the user's wallpaper; a visual editor is the Desktop canvas from §34.
* **Previews and switching (46.21–46.23).** Full-screen live preview before applying; one coordinated 600 ms transformation; "Restore previous" always available (exists via backup).
* **Monitors, sharing, community (46.24–46.27).** Sets store layouts per monitor arrangement; sharing as one `.winorbitset` file (exists); a curated featured list in the repo later.
* **Major reason to choose WinOrbit? (46.28).** Yes: one-click transformations are what NotchPixel's most-viewed reel sells. Together with Taskbar-free mode, this is the marketing story.

## 47. Wallpapers and ambient effects

* **Integration, not an engine (47.01–47.06, 47.23–47.24).** Read Wallpaper Engine and Lively (exists) and pause WinOrbit's own effects when they're fullscreen. No wallpaper collection or engine: that's another product. Small built-in animated backgrounds only inside Music Mode.
* **Desktop layers (47.07–47.10).** Particles, gradients, lighting, rain/snow over the desktop: **no** by default. If ever, one opt-in "weather on the desktop" layer that's tiny and pauses when covered.
* **Reactions and schedules (47.11–47.19).** Wallpaper per profile and per time of day: yes (through sets/profiles, using Windows' wallpaper API). Weather-driven wallpapers: no. Focus simplifies (dims) busy wallpapers; Gaming pauses all decorative effects (already hides for fullscreen); Night reduces brightness through a dimming layer.
* **Dimming layer and edge lighting (47.20–47.21).** A dark overlay can't sit *between* the wallpaper and app windows without injecting into Explorer, and an overlay *above* windows dims the apps too. So dim the *wallpaper* only, by setting a darkened copy of it, and restore the original afterwards. Edge lighting: only inside Music Mode.
* **Stop when covered (47.22).** Always (existing rule: stop work nobody is looking at). Lively does the same [C: Lively wiki].

## 48. The standard music player

* **Competitive? (48.01–48.02).** The 2.1 music view (big cover, clickable lyrics, shuffle, repeat, player choice) is competitive. Refine rather than redesign.
* **Details (48.03–48.13).** Larger art in the expanded panel; art and background colours change together; controls centred; seek bar = slider by default, optional wavy line (planned); elapsed and remaining time, click to toggle; shuffle/repeat when the player allows (GSMTC tells us); volume and output switch inside the panel; "open player" button.
* **Favourites, queue, playlist, history (48.14–48.17).** Windows' media session doesn't expose likes, queues or playlists. No, except a local "recently played" list if the user enables history.
* **Sessions and types (48.18–48.21).** Switch between sessions (exists, 2.1). Podcasts get ±30 s skip and playback speed (planned); videos get a compact layout without lyrics.
* **Equaliser (48.22–48.24).** Already follows the audio; offer 2–3 mini equaliser styles (bars, dots like Dynamic Glass, line). Collapsed: art + equaliser + time; title on hover.
* **Music Mode entry (48.25).** Yes, button + double-click.
* **Missing premium features (48.26).** Smooth art transitions between tracks, the shared-element morph to Music Mode, per-app media hiding (planned), and a "now playing" card when a song changes while the island is collapsed.

## 49. Live radio and ambient sounds

* **Radio (49.01–49.12).** Already rejected ([DECISIONS](../DECISIONS.md)): it means network streaming, a directory service, broken stations and support work, for something dedicated apps do well. The questions don't change that.
* **Ambient sounds (49.13–49.17).** A *small* built-in set (rain, brown noise, café) is different: local files, no network, and directly useful for Focus. **Candidate**, if the sound files can be made or licensed freely (CC0) and kept small (< 5 MB total). Sleep timer for WinOrbit's own sounds: yes; for other players: send pause after N minutes (media session supports pause).
* **Overcomplicated? (49.18).** Radio yes; three ambient loops tied to Focus, no.

Sources: [Microsoft Learn: UserNotificationListener](https://learn.microsoft.com/en-us/uwp/api/windows.ui.notifications.management.usernotificationlistener) and [Notification listener guide](https://learn.microsoft.com/en-us/windows/apps/develop/notifications/app-notifications/notification-listener); [Microsoft Learn: Bluetooth GATT client](https://learn.microsoft.com/en-us/windows/apps/develop/devices-sensors/gatt-client); [Lively Wallpaper performance wiki](https://github.com/rocksdanister/lively/wiki/Performance); [Apple HIG: Live Activities](https://developer.apple.com/design/human-interface-guidelines/live-activities); [WCAG 2.2](https://www.w3.org/TR/WCAG22/); competitor READMEs listed in [09](09-product-and-competitors.md).
