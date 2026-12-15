# Parts XII–XVI: launcher, shelf, focus, calendar, modes, AI and agents, weather, prayer times, devices, edge cases, accessibility, performance

Answers to topics 50–67 of the Feature, UI/UX & Design Research Inventory (15 December 2026). Labels are explained in [README.md](README.md). Earlier answers on the same features are in [05](05-features-and-compatibility.md) and [07](07-ux-governance-growth.md); this file answers the new questions.

---

## 50. The launcher

**Is it useful enough? (50.01) [Measured: feature list].** It already covers apps, settings, actions, recent files, calculator, units, world time, timers, reminders, clipboard search and learns favourites locally. That's more than Windows Search's quick tasks. What's missing is **speed of verbs** and **files**.

* **Where it opens (50.02–50.06).** Keep it a separate centred window (Alt+Space), with an option to open *from* the island (the island stretches into the search bar: a good Taskbar-free-mode "Start"). Restrained solid/frosted surface, not clear glass: it's for reading.
* **What it searches (50.07–50.14).**

| Source | Verdict |
|---|---|
| Apps (incl. Store apps) | Exists |
| Files and folders | **Add**, through the Windows Search index (`SystemIndex` via OLE DB, the documented way): fast, no own crawler. Off if the index is off |
| Windows settings | Exists |
| WinOrbit settings | **Add**: every setting is searchable and opens highlighted |
| Notes, reminders, clipboard | Notes and reminders: add; clipboard: exists |
| Browser bookmarks | No: reading browser profiles is invasive |
| Recent documents | Exists |

* **Commands (50.15–50.16, 50.26–50.27).** Natural-language *verbs* parsed locally, not AI: "timer 10m tea", "remind me at 7 to call", "dark", "mute", "music mode", "profile study", "brightness 50". Users add their own commands: a name + a program/URL/script, which also covers app groups ("work" opens three apps).
* **Ranking and actions (50.17–50.21).** Frequency + recency ranking (exists); contextual actions on results (open folder, run as admin, copy path); thumbnails for images; pin favourites; groups via custom commands.
* **Calculations and conversions (50.23–50.25).** Exist; currency needs online rates, so it stays an opt-in network feature through the gate (with the source listed in PRIVACY.md).
* **Suggestions without cloud AI (50.28).** Yes: time-of-day patterns ("you open Spotify at 9 pm") from local counts only.
* **Plugins (50.29).** Through the same extension route as cards (§60), not a separate system.
* **Better than Windows Search and PowerToys Run (50.30).** Instant (no web results unless asked), verbs that act on WinOrbit features (music, shelf, focus, profiles), and the same look as the island.

## 51. Clipboard history and the file shelf

* **Clipboard tab and confirmation (51.01–51.02).** The tab exists; a brief "Copied" peek in the island is an option, off by default.
* **Previews (51.03–51.04).** Image thumbnails: yes. Link titles: only from the copied text itself or the page title of the browser window it came from; never by fetching the URL.
* **Search, pins, snippets (51.05–51.09).** Search: exists. Pins: yes, and **pinned items are the only ones saved to disk**, after a one-time "Save pinned items?" consent (history itself stays in memory, as today). Snippets/templates: a separate small "Snippets" list in the same tab, typed with a launcher verb (";addr").
* **Sensitive content (51.10) [Measured: `Services/ClipboardHistory.cs`; C: password manager forums].** WinOrbit **already** skips entries marked with the Windows clipboard flags that password managers set (`ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory` = 0). Add: skip entries copied from apps on a user list, and blur previews that look like codes or keys (6–8 digit numbers, long random strings) until hovered.
* **Lock and expiry (51.11–51.12).** Clear on lock: option, off by default; auto-expiry: 24 h default, configurable.
* **Shelf (51.13–51.21).** Multiple files (exists); a welcoming swell when dragging near (see [10 §12](10-island-motion-and-glass.md#12-micro-interactions)); file groups as a stacked-card pile that fans out on hover; tiny thumbnail in the collapsed island while the shelf has items; pin open; screenshots land on the shelf (option); "offer downloads to the shelf": only if the browser's download card is already shown, as an action on it; text and links (exists); groups: no.
* **Too far toward a file manager? (51.22–51.23).** Yes if it gets folders and persistent organisation. Keep it a *temporary* holding area, with "keep until removed" as the only persistence. Everyday value comes from drag-in/drag-out speed and the actions (zip, copy text, send to).

## 52. Focus Mode

* **More than a timer (52.01–52.08).** Yes: starting focus applies the **Focus profile**: quiet island (timer as the glance, rim fills as time passes), decorative widgets hidden, optional dimmed wallpaper, non-urgent cards held until the end, then shown as one summary card.
* **Sessions (52.09–52.10, 52.15).** Pomodoro (25/5), countdown and open-ended; custom durations; optional task name shown in the pill.
* **Sounds and wallpaper (52.11–52.12).** Ambient sounds if that candidate ships ([12 §49](12-design-activities-controls-widgets.md#49-live-radio-and-ambient-sounds)); a Focus wallpaper through the profile.
* **Interruptions (52.13–52.14).** Silence everything except calls, alarms/reminders marked urgent, agent-waiting and battery ≤ 10 %.
* **Statistics and gamification (52.16–52.20).** Daily total and a 7-day bar chart, local. Gamification (levels, streaks): **no**. Research on gamified productivity is mixed, and streaks create guilt; a calm "3 sessions today" is enough.
* **Completion (52.21).** The ring closes, a soft check, one chime if sounds are on.
* **Integrations (52.22–52.24).** Pick a task from the tasks tab; warn if a calendar event starts before the session ends; if prayer times are enabled, offer to end a session at the prayer time.
* **Better than a timer (52.25).** It changes the whole desktop's behaviour in one click and gives everything back afterwards.

## 53. Calendar, notes, reminders

* **Calendar (53.01–53.06).** Month view + an **agenda** list of the next 7 days; the next event as a glance with a countdown in the last 15 minutes; reminder cards in the event's colour.
* **Snooze and natural language (53.07–53.09).** Snooze 5/10/30 min from the card; "remind me tomorrow at 9 to …" (exists via the launcher); quick add event from the calendar tab.
* **Sources (53.10–53.12).** `.ics` import exists. **Subscribed `.ics` URLs** (read-only, opt-in, through the network gate) cover Google/Outlook calendars without OAuth or accounts: the most private way to show work calendars. Local by default.
* **Notes and tasks (53.13–53.20).** Notes from the island (exists); checklists and simple formatting (bold, lists): yes; pin a note as a sticky widget: yes; due dates: yes; projects: no; task completion: a small check animation; daily progress in the tasks widget.
* **The line (53.21–53.23).** WinOrbit is a **capture-and-glance** dashboard. It stops before: sync, sharing, nested projects, recurring-task rules beyond daily/weekly, and rich documents.

## 54. Gaming Mode

* **Dedicated mode (54.01–54.05).** Yes, as the **Gaming profile** that switches on when a fullscreen or listed game starts: island hidden (default) or a minimal pill (option) that shows only calls, low battery and music changes.
* **Stats (54.06–54.09).** FPS: no (needs code inside the game or admin; [DECISIONS](../DECISIONS.md)). Temperatures: no reliable API without drivers. CPU/GPU/RAM: the game bar (Ctrl+Alt+P). Latency: ping to a user-chosen host is possible but sends traffic; opt-in only.
* **Peripherals and music (54.10–54.13).** Controller and headset battery (BLE/`Windows.Gaming.Input`); media controls and the mixer from the hotkey panel without alt-tabbing.
* **Playtime and summary (54.14, 54.17).** Optional local playtime per game, a "2 h 14 m played" card afterwards. Off by default.
* **Quiet and restore (54.15–54.18).** Suppress non-essential cards, pause decorative effects and Music Mode, restore everything after.
* **Anti-cheat safety (54.20–54.21) [B: project rules].** No overlays drawn inside games, no injection, no hooks, no reading game memory. WinOrbit's windows are ordinary top-level windows; it hides during exclusive fullscreen. That is the safest possible approach and should be said in the FAQ.
* **Why gamers would keep it (54.22).** Near-zero cost while gaming (measure and publish it), headset/controller battery, music control without leaving the game.

## 55. Study, work and other profiles

* **Study vs Focus (55.01–55.02).** One engine. Study is a profile that starts Focus with a subject/task name and shows the next deadline.
* **Study extras (55.03–55.08).** Deadlines (countdown widget), subject, goal, minimal clock, calculator (launcher), quick links (custom launcher command "study").
* **Work and coding (55.09–55.11).** Work: next meeting and tasks first. Coding: agent and build activities first.
* **Productivity animation (55.12).** Profiles can pick Calm and a faster speed.
* **What a profile controls (55.13–55.15).** Notification priority, a desktop set, a hotkey each.
* **Custom and automatic (55.16–55.19).** Unlimited custom profiles; triggers by app, schedule, power state, monitor count, headphones; switching back restores the previous profile exactly.
* **Are the existing six different enough? (55.20) [Challenge].** Minimal vs Productivity and Night vs Lo-fi overlap. Merge to **Focus/Study, Gaming, Night, Minimal** plus user profiles; Lo-fi becomes a Music Mode preset.

## 56. Night, ambient and relaxation

* **Night Mode (56.01–56.06).** More than a theme: lower WinOrbit brightness (glass opacity and text colour), Calm motion, warmer accent, fewer cards. **Turning on Windows' Night Light: ask first** (it's a system setting the owner's own rules protect; for users, offer it as an explicit option, and note it relies on an undocumented setting).
* **Ambient (56.07–56.15).** Ambient = Music Mode's Minimal Mono / Clock & music layout without needing music: slow gradient, big clock, next alarm/event, nothing else; stops after a set time or at a set hour.
* **Bedtime (56.16).** Windows has no public "bedtime" setting; use the profile schedule.
* **Overlap (56.17–56.18).** Ambient, Night and Lo-fi share the Music Mode engine; keep **Night** (a profile) and make Ambient and Lo-fi *presets*. Three separate modes would overlap too much.
* **Genuinely relaxing (56.19).** Darkness, slowness, silence of notifications, and nothing that demands a click.

## 57. Smart context and local intelligence

* **Does it need AI? (57.01–57.02).** No. Simple rules cover almost all of the value (see the rules table in [10 §9](10-island-motion-and-glass.md#9-context-awareness)).
* **Detections (57.03–57.11).**

| Signal | How | Verdict |
|---|---|---|
| Meeting started (57.03–57.04) | Microphone in use by a known call app (privacy dots already detect it) | **Yes**: quiet mode + mic pill |
| Music starts (57.05) | Media session | Exists |
| Gaming (57.06) | Fullscreen + process list | Exists |
| Headphones connected (57.07–57.08) | Audio endpoint change | Card yes; auto-profile optional |
| External monitor (57.09) | Display change | Restore that arrangement's widget layout: **yes** |
| Unplugged (57.10–57.11) | Power state | Low-resource profile on battery: yes, optional. Extra effects while charging: no |

* **Learning (57.12–57.14).** The launcher already learns; Control Centre tiles don't reorder themselves (muscle memory beats cleverness).
* **Control and privacy (57.15–57.17).** One switch disables all automation; everything local; every automatic switch says why with an Undo.
* **Predictable (57.18).** Same trigger → same result, visible rules, easy undo, never during active typing or a call.
* **Distinguishing (57.19).** Meeting quiet mode via mic detection, and monitor-aware layouts.

## 58. Coding agents

**Current state [Measured: pipe format in [PIPE-PROTOCOL.md](../PIPE-PROTOCOL.md)].** Agents send status lines (`agent` field) through the local pipe; the Agents tab and activities show them. Island (exuupery) now goes further: **answering Claude Code and Codex permission prompts from the island**.

* **What to show (58.02–58.06).** Agent name, project folder name, state (planning / working / testing / waiting / done / failed), elapsed time, and a short last message. Task counts only if the agent sends them. All of this already fits the pipe's fields.
* **Several agents (58.07–58.09).** Yes: one row per agent in the tab; the most urgent one in the capsule. Distinguish by a small logo-free icon and the agent's name (no third-party logos in the app). Working = slow rim shimmer; waiting = attention pulse ([10 §13](10-island-motion-and-glass.md#13-activity-specific-animations)).
* **Waiting for approval (58.10).** Stays visible until resolved. It's the most valuable state.
* **Build results (58.11–58.12).** Distinct done/failed cards (green check vs red cross + the failing step).
* **Click to return (58.13).** Yes: bring the terminal window that started the agent to the front (the pipe can carry the terminal's process id; Windows allows bringing your own launched windows forward in most cases).
* **Approve from the island? (58.17–58.18) [Challenge].** **Not by default.** Approving a shell command from a glanceable pill without seeing its full context is risky, and an attacker who can write to the pipe could fake a prompt. If ever built: Claude Code's documented hooks only, shows the *full* command, requires a deliberate click, and is off by default. Status-only remains the safe default.
* **Privacy (58.19).** Show summaries the agent chose to send; never read transcripts or prompts from disk for display.
* **Developer dashboard and project widget (58.14–58.15).** The Agents tab is the dashboard; a small widget can mirror it.
* **More tools (58.16).** Any tool that can run a command can use the pipe: provide ready snippets for Claude Code hooks, Codex, Aider, opencode, `dotnet test`, npm scripts.
* **A strong feature? (58.20).** Yes for developers, and it's free, local and documented, unlike Island's Pro version.

## 59. AI usage and assistant features

* **Usage (59.01–59.06) [Measured: 2.1 feature].** The AI usage tab reads Claude Code's own local logs (opt-in). Show session and weekly usage only where the numbers come from official sources (Anthropic doesn't publish a public per-user quota API for subscriptions, so plan limits are estimates and must be labelled). Model name: from the logs. A small progress ring; a warning card at 80 %; visible during active coding: as a side glance.
* **Several providers (59.07–59.08).** Through the same local-log approach where each tool keeps logs (Codex, etc.); separate from agent status (different job).
* **Shortcuts and chat (59.09–59.11).** Shortcuts to installed AI apps: yes (launcher). The built-in AI chat (2.1, opt-in, local model or your own key) stays a tab, not a headline.
* **Official mechanisms only (59.12).** Yes: API keys the user creates, or local models. Never reuse browser sessions or scrape web apps.
* **Siri-like voice assistant (59.13–59.14).** No. Windows already has voice typing (Win+H) and Copilot; a voice assistant needs always-listening audio, which conflicts with privacy-first.
* **Local commands first (59.15–59.16).** Yes: the launcher's verbs handle actions without any model; AI only for open questions.
* **Optional, and identity (59.17–59.20).** Entirely optional and off by default (already the rule). Appropriate: summarise clipboard text, rewrite selected text, explain an error, chat. Leave to dedicated apps: agents that act on the PC, long documents, image generation, anything needing an account.

## 60. Plugins and user-made features

**Recommendation (60.01, 60.21–60.24) [Inference; earlier analysis in [05](05-features-and-compatibility.md)].** A **restricted, declarative** extension system beats unrestricted plugins for a lightweight app. Three levels:

1. **Data in, WinOrbit draws it:** the pipe (cards, activities, agent status). Exists. Covers most needs (60.02, 60.22).
2. **Declarative items:** small JSON files for launcher commands, Control Centre tiles that run a command or open a URL, island tabs built from standard components (title, list, buttons, progress), widgets built the same way (60.03–60.06, 60.11–60.14). WinOrbit renders them with its own components, so they always match the design (60.14).
3. **Visual presets:** themes, materials, Music Mode presets, desktop sets as shareable files (exist or planned) (60.07–60.09, 60.13).

* **Not doing:** running third-party code inside WinOrbit (DLL plugins). They'd break the "no hooks, no injection, low memory" promises and make crashes WinOrbit's problem.
* **Safety (60.15–60.16, 60.19).** Items that run commands are disabled until the user approves each one, show what they run, and list their last run time. Resource indicators matter only for code plugins, which we're not doing.
* **Sharing (60.17–60.20).** Local files first; a curated list in the repo later (pull requests reviewed by the owner). One library for themes, sets, presets and items.
* **Automation rules (60.10).** Yes, the profile trigger system with user rules.
* **Creative freedom (60.24).** Users choose content and arrangement; WinOrbit keeps material, motion and spacing. That keeps every user-made item looking like WinOrbit.

## 61. Weather

**Current [Measured: code].** Weather is opt-in, uses **Open-Meteo** with a city the user types (no IP or GPS lookup), refreshes at most every 30 minutes while visible ([PRIVACY.md](../PRIVACY.md)).

* **Attribution (new finding) [B: Open-Meteo terms].** Open-Meteo's free API is for **non-commercial** use (WinOrbit is free and non-commercial, so it qualifies) and its data is licensed **CC BY 4.0**, which requires credit. Add a visible "Weather data by Open-Meteo.com" line with a link in the weather page and the About page.
* **Collapsed island (61.01–61.02).** Optional glance: temperature + condition icon.
* **Icons and effects (61.03–61.07).** Animated icons, subtle (drifting cloud, falling drops), static under Reduced Motion. A light rain shimmer on the island's glass when it's raining (Island's "the pill drips" shows the appeal): a candidate, opt-in, very subtle. Sunny/night tints: only in the weather panel, not the whole island.
* **Panel content (61.08–61.13).** Hourly (next 12 h), daily (7 days), precipitation chance, wind and humidity, sunrise/sunset: all from the same Open-Meteo call. Air quality is a separate Open-Meteo endpoint: optional.
* **Alerts (61.14–61.15).** "Rain soon" exists; extend to "big temperature drop tomorrow" only if asked.
* **Backgrounds and widget (61.16–61.17).** The panel background shows the condition as a soft gradient sky; the widget uses the same.
* **Locations (61.18–61.19).** Multiple saved cities, switch with one click; manual city only (as now).
* **Premium (61.20).** Calm sky gradients, real typography for the temperature, hourly graph as a smooth line, no clip-art.

## 62. Prayer times and world clock

* **Prayer times (62.01–62.13) [B/C: Adhan library family, MIT].** A good **optional module**: valuable to a large audience, competitors Nova and Gili have it, and it works **fully offline** (astronomical calculation from coordinates and a method). Recommendation:
  * calculation methods and juristic options (Muslim World League, Umm al-Qura, ISNA, Egyptian, Karachi, etc.) and manual minute adjustments, because conventions differ by community;
  * the next prayer and a countdown as an island glance; a full-day schedule widget; a distinct, calm card style; optional adhan sound (user-provided file, or none);
  * respects Focus and presenting (shows a quiet card instead of sound);
  * Ramadan: suhoor/iftar times as a profile; Hijri date as an optional clock line (Windows' `UmAlQuraCalendar`/`HijriCalendar` in .NET give it offline).
  * Implementation: port the Adhan calculation (MIT) into a small `internal static` class with tests against published timetables. No packages (project rule), no network.
  * Location: the same typed-city coordinates as weather, or manual latitude/longitude, stored locally.
* **World clock (62.14–62.18).** Multiple cities (launcher already does world time); day/night shown by a sun/moon dot and a lighter/darker row; reorderable; local weather per city only if weather is on; a compact "second city" glance.
* **Separate module (62.19–62.20).** Yes, off by default and invisible until enabled. Specialised features coexist with a general app when they're modules, not defaults.

## 63. Devices

* **Devices view (63.01–63.03, 63.11).** One "Devices" page (island tab or Control Centre detail): Bluetooth devices grouped by type (headphones, keyboards, mice, controllers), connection type, battery where available.
* **Battery data honesty [B/C: Microsoft Learn GATT client; developer reports].** Bluetooth **LE** devices expose the standard Battery Service, readable through Windows' GATT APIs (some devices refuse without pairing). **Classic Bluetooth** headsets have no documented WinRT battery API; Windows' own Settings shows some of them via internal properties. Show "battery not reported" rather than guessing.
* **Presentation (63.04–63.06).** Device-type icons with a battery ring (no illustrations of specific products); user-renamed devices and icons: yes, cheap.
* **Warnings (63.07–63.08).** Low battery at 15 % per device; "charged" only if the device reports charging state (rare).
* **Audio (63.09–63.10, 63.14).** Volume per output; connect/disconnect paired audio devices; list outputs (exists).
* **Storage and monitors (63.12–63.13).** External drives with free space and safe eject; monitor list with resolution, refresh rate and brightness.
* **Phones (63.15–63.18).** Phone Link has no public API; Bluetooth-paired phones may expose battery over BLE in some cases. Phone transfer by QR remains rejected ([DECISIONS](../DECISIONS.md)): it opens a network port on the LAN. Companion apps: no.
* **Worth it? (63.19–63.20).** Yes for battery visibility and one-click audio reconnect, which Windows hides behind Settings.

## 64. Fullscreen, visibility and screen space

* **Hiding (64.01–64.05).** Hide for exclusive fullscreen, fullscreen video and slide shows (exists); per-app lists (exist); borderless-window games are detected as fullscreen when they cover the monitor (verify per game).
* **Urgent override (64.06).** Only calls and battery ≤ 5 %, shown as a small pill at the edge, never over the game's centre.
* **Getting it back (64.07–64.10).** Hotkey (exists); an optional 4 px handle at the edge; pushing the pointer against the edge for 300 ms reveals it; returns with a short drop-in after fullscreen ends.
* **Obstruction (64.11–64.13).** Hide-when-window-reaches-the-pill (Island's approach) and an optional reserved strip (see [10 §7](10-island-motion-and-glass.md#7-shapes-position-and-appearance)). Per-app positions: no (too much to manage).
* **Device differences (64.14–64.18).** Laptop defaults: Slim size, battery glance, effects lower on battery. Ultrawide: wider expanded panels. Portrait: narrower panels. Touch: 40 ep targets. Per-monitor placement: the island lives on one chosen monitor.
* **Monitor disconnect (64.19).** Move widgets to the primary monitor, return them on reconnect.
* **Present vs invisible (64.20).** Present on change, invisible at rest, gone in fullscreen, back on demand.

## 65. Mouse, keyboard, touch

* **Hover vs click (65.01–65.03).** Hover = peek (small, after 250 ms); click = open. Hover-to-open as an option with an adjustable delay. Never open fully on a pass-by hover (it's the top complaint about islands near browser tabs).
* **Wheel (65.04–65.06).** Over the capsule: volume; over art: next/previous track (with Shift to avoid accidents); over activities: cycle. Accidental-change guard (65.18): ignore wheel input for 300 ms after the pointer arrives.
* **Other buttons (65.07–65.09).** Middle-click: play/pause (configurable); double-click art: Music Mode; right-click: context menu (quiet, through mode, settings, hide for 1 h).
* **Drag and touch (65.10–65.13).** Drag along the edge to move (exists); touch: swipe down/up to expand/collapse, swipe sideways to skip (exists); pinch to resize widgets in edit mode only.
* **Keyboard (65.14–65.15).** Every major feature has a rebindable shortcut (most exist; add Music Mode, mic mute, through mode, Control Centre).
* **Settings (65.16–65.17).** A small animated diagram for each gesture; each gesture can be turned off.
* **Consistency (65.19–65.20).** Scroll = adjust/cycle, click = open/act, right-click = options, double-click = go bigger. Learnable without a tutorial.

## 66. Accessibility

* **Follow Windows (66.01).** Yes: Animation effects (Reduced Motion), text size, high contrast, dark/light, transparency effects off → solid surfaces.
* **Motion (66.02–66.05) [B: WCAG 2.3.3 AAA, 2.3.1 A].** Every animation has a reduced version (exists: snap/fade); separate switches for "spring overshoot" and "pulsing/flashing" effects; a Calm Music Mode preset (Minimal Mono).
* **Text (66.06–66.07).** Scale all text with Windows' text size; the island grows in height to fit, never truncates the time.
* **Contrast (66.08–66.09).** A high-contrast theme that uses system colours; glass becomes solid automatically under high contrast.
* **Colour (66.10–66.11) [B: WCAG 1.4.1].** Every status has an icon or text, not just colour; a colour-blind-safe accent set (avoid red/green as the only pair: use blue/orange for good/bad).
* **Lyrics (66.12–66.13).** A readability-first lyric mode (static line, large text, high contrast) and "still background" in every preset.
* **Keyboard and screen readers (66.14–66.16).** Visible focus rings everywhere; UI Automation names on every interactive element; the launcher fully keyboard-driven (it is). An accessibility pass is planned ([FEATURES](../FEATURES.md#quality-and-reach)).
* **Touch, sound and visual alternatives (66.17–66.19).** 40 ep touch targets; every sound has a visual equivalent; important visual alerts can optionally play a sound.
* **Animated and accessible? (66.20).** Yes: identity lives in shape and material, which survive with motion turned off.

## 67. Performance as part of the experience

* **Quality modes (67.01–67.04).** One **Visual quality** setting: Efficient / Balanced (default) / Full, picked automatically from the GPU tier (`RenderCapability.Tier`, iGPU detection) and overridable.
* **Explaining cost (67.05, 67.16–67.17).** Show *measured* costs next to expensive options ("Live glass: about +4 MB, under 1 % CPU on the test PC"), taken from `/winorbit-measure` runs, labelled with the PC they came from. A simple "What's using resources" panel listing the active extras.
* **Frame rates (67.06–67.07).** Visualisers capped at 30 or 60 fps (setting); animations are time-based and already follow each monitor's refresh rate.
* **Pausing (67.08–67.13).** Live glass updates less when the background is still; Music Mode and decorative widgets pause when hidden or covered; reduced effects on battery and while gaming; drop a tier when frame times rise.
* **Opt-in expensive effects (67.14).** Yes (Live glass is already opt-in).
* **Low-end PCs (67.15).** Static glass + springs still look premium; that is the Efficient mode.
* **One switch (67.18).** "Reduce effects" in the Control Centre and tray: turns off live glass, lens flex, visualisers, light sweeps until switched back.
* **Best value effects (67.19–67.20) [Inference; measure to confirm].** Highest perceived quality per cost: static blurred-wallpaper glass, the lens (shader on a small area), springs, album colour. Lowest value per cost: continuous Live glass over a static wallpaper, particle effects, full-screen blurs that animate.
* **Never compromise for idle memory (67.21).** Responsiveness (keep the island's visuals ready, so it opens in one frame), correctness and accessibility.
* **Premium active, light idle (67.22).** Yes: build heavy things lazily, release them on close (Music Mode, game bar already work this way), keep idle CPU near zero with change notifications.

Sources: [Microsoft Learn: UserNotificationListener](https://learn.microsoft.com/en-us/uwp/api/windows.ui.notifications.management.usernotificationlistener); [Microsoft Learn: Bluetooth GATT client](https://learn.microsoft.com/en-us/windows/apps/develop/devices-sensors/gatt-client); [Open-Meteo terms](https://open-meteo.com/en/terms) and [licence](https://open-meteo.com/en/licence); [Adhan prayer-time library (MIT)](https://github.com/batoulapps/Adhan); [Lively Wallpaper performance wiki](https://github.com/rocksdanister/lively/wiki/Performance); [WCAG 2.2](https://www.w3.org/TR/WCAG22/); [Island (exuupery) README](https://github.com/exuupery/island); clipboard flag discussion in [CopyQ's security notes](https://copyq-czech.readthedocs.io/cs/stable/_sources/security.rst.txt) and [Bitwarden community](https://community.bitwarden.com/t/new-failure-with-acetext/71884).
