# Parts I–II: what WinOrbit should become, missing features, competitors, original ideas

Answers to topics 1–5 of the **Feature, UI/UX & Design Research Inventory** (15 December 2026). Labels and sources are explained in [README.md](README.md). Nothing here is approved: candidates that survive go to [FEATURES.md](../FEATURES.md) under *Research candidates*, and the owner decides.

---

## 1. What WinOrbit should become

**The one-sentence answer (1.01–1.06) [Inference].** WinOrbit should be **the island that replaces Windows' taskbar**: a small, beautiful, always-there status object that grows into whatever you need (music, controls, launcher, shelf, agents) and gets out of the way the rest of the time. Everything else hangs off the island.

* **Island or whole desktop? (1.04, 1.06).** The island stays the centre. Widgets, desktop sets and Music Mode are rooms you reach *from* the island, not separate apps. A user should be able to describe WinOrbit as "the island" and not be wrong.
* **Apple-style ecosystem? (1.05).** Borrow the *idea* (one material, one motion, every surface related), not the look. Windows users don't have the phone, watch and AirPods that make Apple's ecosystem work, so "ecosystem" here means *your PC's own parts* (audio devices, monitors, battery, peripherals, agents) talking through one surface.
* **Separate tools or one experience? (1.07).** One. The rule: **every panel opens by morphing out of the island and closes back into it**, with the same spring, glass and corner language. The launcher, Control Centre and Music Mode already share the glass; the motion should make the link visible.

**Recognition, recommendation, loyalty (1.08–1.11, 1.14).**

| Question | Answer |
|---|---|
| What makes it recognisable in 2 seconds (1.08) | The liquid lens bending the wallpaper at the island's edge, plus the droplet split into side bubbles. Atoll has refractive glass too ([competitor test](#4-competitors)), so the *motion* (droplet split, condensing content) must carry the identity, not the glass alone. |
| What makes people recommend it (1.09) | Taskbar-free mode: "my desktop looks like a Mac/phone and I got 48 px of screen back", plus a Music Mode worth filming. |
| What makes them refuse to go back (1.10) | Things they touch every hour: the media pill, per-app volume and output switching, the file shelf, Alt+Space launcher, copy-text. |
| What they'd miss after uninstalling (1.11) | The same list. Visual effects are what people install for; utilities are why they stay. |
| Industry-leading potential (1.14) | Liquid lens, droplet side bubbles, the pipe protocol for scripts and agents (no competitor documents an equivalent public format), privacy (zero network by default). |

**What weakens the identity (1.13) [Challenge].** Breadth without hierarchy: 13 themes, 17 clocks, 13 widgets, 7 palettes, Rainmeter manager and Windows tweaks all compete for attention in Settings. None is bad; together they make WinOrbit read like a toolbox rather than a product. Fix by curating what Settings shows first (§34 in [12](12-design-activities-controls-widgets.md#34-settings)), not by deleting features.

**Aesthetics, productivity, entertainment or intelligence? (1.15–1.16).** Order of priority: **aesthetics that serve a job** → productivity → entertainment → intelligence. They coexist if only one is on screen at a time: the island shows *one* thing collapsed and *one* panel expanded. Overload comes from showing several at once, not from having many.

**What WinOrbit should refuse to become (1.17).**

* A wallpaper engine (Lively and Wallpaper Engine already do that; WinOrbit reads them).
* A notes/tasks/calendar suite (keep quick capture; leave real planning to real apps).
* A file manager (the shelf is a short-term holding area).
* An AI-first assistant (AI stays an opt-in tab).
* Anything that injects into Explorer or games, needs admin, or phones home.

**Feeling part of Windows (1.18–1.20).**

* Respect Windows settings without being asked: accent colour, dark/light, Reduced Motion (Animation effects), text scaling, high contrast, Focus/Do Not Disturb, Energy Saver.
* Use Segoe UI Variable and Fluent icons where they're the system's language (status icons), and WinOrbit's own lettering only where it is decoration (clocks, Music Mode).
* **Not an Apple imitation (1.20):** Apple's island hides a camera; WinOrbit's is a *lens* you can see through. Lean into what only a desktop can do: refraction of the real wallpaper, four edges, a mouse that hovers, multiple monitors, keyboard shortcuts, wide screens. Avoid black pill + SF-style typography + iOS icons as a set.
* **If a premium brand designed it (1.19):** fewer choices on the surface, one flagship look shown in every screenshot, every default already good, and nothing that looks like a settings dump.

## 2. Questioning every feature

The 30 questions in topic 2 are a checklist, not questions with one answer. They are applied to every existing feature in [14 §68](14-feature-decisions-and-inventory.md#68-existing-features-keep-redesign-merge-or-remove) and folded into a scoring card in [14 §74](14-feature-decisions-and-inventory.md#74-feature-comparison-framework). The short version that every new feature must pass, building on the [feature admission test](../PLAYBOOK.md#feature-admission-test):

1. **Job (2.01–2.06):** name the problem in one sentence and who has it weekly. If you can't, it's decoration and must earn its place visually.
2. **Windows already does it? (2.07–2.08):** only add it if WinOrbit is faster (fewer clicks) or clearly nicer.
3. **Overlap (2.09–2.10):** if two features answer the same job, merge them (example: the System glance and the game bar's stats share one sampler and one look).
4. **Where it lives (2.17):** collapsed island = glanceable state; expanded island = one-handed actions; widget = ambient, always visible; window = anything you configure or read for more than ten seconds; Settings = set once.
5. **Default (2.15–2.16, 2.27):** off unless it is useful to almost everyone and costs nothing measurable. Turning it off must leave no trace.
6. **Missing data (2.28):** every feature must have a designed empty state ("No lyrics for this song", not a blank box).
7. **Cost (2.24):** measure with `/winorbit-measure`; no feature may raise idle CPU or private memory when its switch is off.

## 3. What is missing

**Basics every island should have (3.02) [C: 24 competitors compared].** Media with controls, volume/brightness feedback, battery and charging, notifications, clipboard, file shelf, timer, calendar glance, fullscreen hiding. **WinOrbit has all of them.**

**The real gaps (3.01, 3.24) [Measured against the competitor tables in §4].**

| Gap | Who has it | Recommendation |
|---|---|---|
| Taskbar replacement (dock) | NotchPixel, Grump Notch | Already the next headline ([FEATURES](../FEATURES.md#-taskbar-free-mode-the-next-headline)) |
| Click-through ("through") mode | Island (exuupery) | Add: the collapsed island lets clicks pass, opens only on hotkey or a deliberate hover |
| Panel never steals keyboard focus, so a clipboard click pastes at the caret | Island (exuupery) | Verify WinOrbit's behaviour, then fix if needed. This is a quality bar, not a feature |
| Peripheral battery hub (mouse, keyboard, headset, controller) | Island, NotchX | Add as a Devices view (Bluetooth LE battery is documented; classic Bluetooth is not, see [13 §63](13-modes-ai-devices-edge-cases.md#63-devices)) |
| Download progress beyond the browser (Steam etc.) | Island | Research: only possible where the app exposes progress; never by reading other processes' memory |
| Voice to text | Island (Pro) | Not now: Windows already has Win+H dictation. A shortcut that calls it is enough |
| Colour picker, QR from screen | Island, NotchX | Small, local, cheap: candidates for the Screen tools |
| Islamic prayer times | Nova, Gili | Optional module, offline calculation ([13 §62](13-modes-ai-devices-edge-cases.md#62-prayer-times-and-world-clock)) |
| Translations | NotchPixel (21 languages), Island (2) | Planned already |

**By audience (3.05–3.11).**

* **Laptops:** battery time remaining, charge limit awareness, low-power profile when unplugged, brightness per display, lid/hotspot status. Laptops are untested: test first ([FEATURES › Quality](../FEATURES.md#quality-and-reach)).
* **Gamers:** a minimal in-game pill (music, Discord-free volume mixer, headset battery) that uses no overlay injection; the existing game bar for CPU/GPU/RAM. No FPS counter: it needs code inside the game ([DECISIONS](../DECISIONS.md)).
* **Students:** focus sessions with a task name, exam/deadline countdown widget, timetable widget, quick calculator. These are cheap and local.
* **Professionals:** next-meeting countdown with a join link from `.ics`, mic mute shortcut with call length, quiet mode while presenting.
* **Customisers:** one-click desktop sets with previews, clock lettering, shareable presets, Rainmeter coexistence.
* **Music lovers:** Music Mode ([11](11-music-mode.md)), output switching, lyrics.
* **No music playing (3.11):** the collapsed island must still be worth looking at: time + one chosen glance (next event, weather, battery, agent status), never empty by default.

**One-interaction tasks (3.12–3.14) [Inference].** Switch audio output, mute mic, toggle dark mode, lock, screenshot, copy text from screen, start a 25-minute focus, show the desktop, reconnect headphones. All belong on the Control Centre or as launcher verbs. Hard-to-reach Windows information worth surfacing: what is using the microphone/camera (done), what is keeping the PC awake, which app is playing sound, storage almost full, Bluetooth battery.

**Replaceable apps and phone/Mac ideas (3.15–3.21).** WinOrbit can replace: EarTrumpet-style volume apps, simple launchers, clipboard managers, single-purpose clock widgets. From phones: per-app notification grouping, live activities with progress, Do Not Disturb schedules. From macOS: the notch shelf (Yoink/Dropover), Now Playing menu-bar, Raycast-style launcher verbs. From gaming overlays: a hotkey-summoned stats strip that never touches the game (WinOrbit's game bar).

**Hidden features (3.22).** Profiles' automation, the pipe protocol, copy text from pictures on the shelf and the Liquid Glass Editor are buried. Surface them through tips at the moment they'd help ([12 §35](12-design-activities-controls-widgets.md#35-first-launch-and-onboarding)).

**Integrations that multiply value (3.23).** Calendar + focus (don't start a 50-minute session 10 minutes before a meeting); music + Night profile (warmer Music Mode); shelf + screenshots (new capture lands on the shelf); agents + notifications (agent waiting = the one card allowed through Focus).

**The killer feature (3.25) [Inference].** **Taskbar-free mode done properly**: hide the taskbar, give back the space, and move its jobs (apps, clock, status, volume) into the island and a dock that share one material. It is useful every minute, visible in every screenshot and no other free app does it cleanly.

## 4. Competitors

### What was tested and how

* **Earlier (2–3 Dec 2026):** 21 Store/winget apps installed, run and measured; 9 open-source repos read. Results are kept in the owner's private notes; the public summary is in [02 §15](02-research-and-product.md).
* **This round (15 Dec 2026):** the three apps the owner added.

| App | Source | How it was tested | Result |
|---|---|---|---|
| **rajsriv/dynamic-island-for-windows** (Python, PyQt6, 66 stars, v1.8, Apr 2026) | Open source, read in full (2,065 lines) | Run from source in a separate Python environment in the session's scratch folder. Its own functions were called to step through every state (no mouse or keyboard driving). Only its own window was rendered (Qt `grab()`); 36 frames per state, the sharpest settled frame kept | 19 clean frames. **104 MB private memory, 1.53 % idle CPU** (all cores, 5 s). WinOrbit at idle: 0.078 % CPU, 61 MB private with extras off ([TEST-REPORT](../TEST-REPORT.md)) |
| **exuupery/island** (Tauri-style installer, 217 stars, v1.2.14, 25 Nov 2026) | Closed source; README, screenshots and demo only | **Not run.** An unsigned, closed-source installer from an individual is untrusted software; running it is outside the project's safety rules. Reviewed from its README and the 31 images the owner saved | Feature list below |
| **Jent12312/Dynamic_Glass** (WPF .NET 8, 4 stars, v1.4.2, 15 Dec 2026) | Closed source; README and screenshots only | **Not run**, same reason. Reviewed from its README and 14 saved images | Feature list below |

### What each one teaches

**rajsriv (Python) [Measured].**

* **Looks:** a black capsule (date + time) that scrolls through six full-colour panels: System (green), Media, Weather (blue), "Next up" tasks (gold), "December progress" dot grid (purple), Basics (power/apps). Each panel owns one saturated gradient. Bold, readable, but the gradients clash with each other and with most wallpapers.
* **Good ideas:** scroll-wheel paging through panels; a month-progress dot grid (days passed vs. left) is a lovely glance; the "Notch Nook" style that attaches to the top edge.
* **Lessons in what not to do:**
  * It **adds itself to Windows startup on every launch without asking** (writes `HKCU\…\Run`). Our test blocked the write.
  * The Basics panel runs **shut down / restart with a single click** and no confirmation. Destructive actions need a second press (Island does "press twice"; WinOrbit should do the same everywhere).
  * It **goes online by default** (LRCLIB for lyrics, Open-Meteo for weather with a hard-coded default city). Open-Meteo's free API is non-commercial only and needs attribution [B: Open-Meteo terms].
  * It **polls the cursor every 25 ms and repaints every 16 ms**, which is why idle CPU is 20× WinOrbit's. Confirms the project rule: change notifications over polling.
  * "Liquid Glass" style can't show in a capture of its own window and looked identical to Default in the frames, so its glass depends on Windows' blur behind the window.

**Island by exuupery (closed source) [D: README and screenshots].** The strongest new competitor on features and polish.

* **The pill is alive:** a "ferrofluid" lower edge that reaches toward the cursor, spikes to the music in the album colour, drops a bead when something good happens and sags when you're away; drips when it rains. 30 optional characters (Pro) with eyes that follow the cursor.
* **Tabs:** Home (player, volume, quick actions, launcher with groups and per-shortcut hotkeys), clipboard (search, pins, QR), shelf + phone by QR, text tools (wrong-layout fix, cases, JSON/Base64/URL, AI rewrite), AI chat (any OpenAI-compatible API, or opens web chat sites), note with timer and natural-language reminders, weather (MET Norway, no key, cities typed by name, never guessed from the IP), controls (Wi-Fi list, Bluetooth with battery, VPN clients, dark mode, load, brightness, power actions needing two presses).
* **Live pill states:** music, downloads (including Steam), mic/camera dots with mute, keyboard layout, Bluetooth device charge, load, Windows notifications, VPN with country and IP, screen and OBS recording, AI agents (Claude Code, Codex, opencode) that can be **answered from the island** (allow/deny).
* **Thoughtful details:** never takes keyboard focus; "through mode" (click-through); three ways out of the browser-tab conflict (auto-hide, per-app hiding only when the app's window reaches the pill, notch mode that reserves a strip); hidden from screenshots by default; pill widens or turns into a mini player for music.
* **Business:** free core, one-time Pro (about $4.99) with a 14-day full trial. English and Russian.

**Dynamic Glass (closed source) [D: README and screenshots].**

* Frosted dark-glass panel with tabs (Dynamic, Drag & Drop, Clipboard, Events, Widgets); two equaliser styles ("3D Matrix" and "Dot Spectrum") that are genuinely distinctive.
* Smart search with an in-island **web browser**; clipboard that recognises HEX colours and links; QR transfer to phone; offline OCR (Russian/English); widget hub (CPU/RAM, timer, notes, weather, translator, currencies, calendar, mixer, disks, power); AI that "works without a key (free model)", which means prompts go to the developer's chosen server; a **VirtualBox bridge** that opens a local web port.
* "Control Studio" settings with large visual theme cards (Ice, Amber, Emerald, Lilac) and equaliser previews: a good model for picture-first settings.

### Answers to topic 4

**Best overall (4.01–4.03).** On features: Island (exuupery) and NotchX lead; on looks: NotchPixel and Smart Notch; on openness and tests: WinIslands and Atoll; on cost: WinOrbit and Nova Island. **Shared features done better elsewhere:** Island's focus-safe paste and through mode; NotchPixel's one-tap setup; Crest's theme gallery; Dynamic Glass's equaliser styles.

**NotchPixel (4.04–4.07) [D: its reels, 79K–113K likes].** Attractive because it sells a *whole desktop* in one step (glass taskbar, notch, live wallpaper, big day clock) and shows it in a dark room. **Take:** the one-step transformation and the floating glass bar idea (= Taskbar-free mode, done without Explorer injection). **Avoid:** the paid trial wall, the injected taskbar styling, the 150 MB "glass look" claim style of marketing.

**VoxelVerse (4.08–4.10) [D: reels].** Attractive because the screen glow and 31 lyric styles turn listening into a show. What animated-lyrics apps lack: honest timing (most fake word sync), readability at a distance, and restraint. WinOrbit's opening: a few excellent styles that stay readable ([11](11-music-mode.md)).

**Apple's Dynamic Island (4.11–4.13) [B: Apple HIG, Live Activities].**

* **Does well:** three clear sizes (compact, minimal, expanded); the expanded view is a larger version of the compact one so layouts carry over; one tint colour per activity; motion that always explains where content came from.
* **Does poorly:** limited room for more than two activities; little user control; hard to discover that it's touchable.
* **Unsuitable for Windows:** hiding a camera (no camera to hide), touch-and-hold as the only way in (a mouse hovers), one fixed position (monitors differ).

**Other sources of ideas (4.14–4.22).**

| Source | Lesson |
|---|---|
| macOS notch apps | Shelf on drag, now-playing in the notch, "the notch is invisible until used" |
| Rainmeter | Users love *composition* (placing pieces freely); hate editing text files. Give free placement with a grid, never config files |
| Wallpaper Engine | Pause when covered, on battery or fullscreen; per-monitor choice; a gallery with previews |
| Launchers (Raycast, Flow, PowerToys Run) | Verbs, not just search: "timer 10", "mute", "dark". Instant, keyboard-only, extensible |
| Premium music players | Big art, calm typography, colour from the cover, lyrics as a first-class view |
| Phone lock screens | Huge time, one widget row, depth effect (subject over clock) |
| Car infotainment | Big targets, glanceable in under a second, no deep menus |
| Game HUDs | Information at the edge, strong contrast, animated only when it changes |
| Streaming overlays | "Now playing" and alerts designed to be captured: a clean capture mode matters |

**Neglected by competitors and repeated complaints (4.23–4.24) [C/D].** Neglected: accessibility (Reduced Motion, keyboard use), honest privacy (several send data by default or route AI through their own server), multi-monitor and DPI correctness, low idle cost. Repeated complaints in reviews and our tests: covers browser tabs, steals focus, high RAM (WebView2/Electron apps at 250–570 MB), onboarding in the wrong language, paywalls after trials, untranslated strings.

**Switching (4.25–4.26).** Users leave a paid app for WinOrbit for: free with no trial wall, lower RAM, privacy, open source. They'd pick a paid app for: a single killer feature WinOrbit lacks (taskbar styling, phone transfer), more languages, or a look they love. **Fewer but better (4.27):** yes, if the few are the daily ones and they are visibly more polished.

**Original combinations (4.28).** Ferrofluid edge + refractive lens = a glass droplet whose rim responds to the cursor and the music (WinOrbit's own version of "alive"). Shelf + launcher = drop a file, type a verb ("zip", "send to", "copy text"). Agents + Focus = the only interruption allowed during focus is an agent waiting for you.

## 5. Original and experimental ideas

Rated **Strong** (worth a prototype), **Maybe** (only after the basics), **No** (rejected).

| Idea (question) | Verdict | Why |
|---|---|---|
| Island changes look by activity: gaming, study, music, work (5.01–5.02) | **Strong**, via profiles | Rules users can see and override; never silent guessing |
| Urgency through motion, not text (5.03) | **Strong** | One "attention" motion (a slow double pulse of the rim) recognisable before reading; never flashing (WCAG 2.3.1 [B]) |
| Widgets merge into the island when used (5.04) | Maybe | Beautiful but hard to make reliable across monitors |
| Activity card expands into a full app (5.05) | **Strong** | The island → Music Mode morph is the flagship example |
| Island as a miniature workspace (5.06) | No | That's a second desktop; it crowds the purpose |
| Temporary floating elements only when relevant (5.07) | **Strong** | E.g. a timer that detaches to a corner during fullscreen |
| Related notifications merge into one card (5.08) | **Strong** | "3 messages from Discord" instead of three cards |
| Themes from album art (5.09) | Already partly (album colours on glass); extend to Music Mode only |
| Whole desktop responds to music (5.10) | Maybe | Only as a Music Mode/desktop-set option, off by default; costs GPU constantly |
| Scenes that change through the day (5.11) | **Strong** | Cheap: palette and wallpaper dim by time of day |
| Shape adapts to the information (5.12) | **Strong** | Already the capsule fits its content; extend to purpose-made shapes for timer (ring) and music (wide) |
| Notifications orbit the capsule (5.13) | Maybe | Matches the *Orbit* name; must stay readable; test as the side-bubble layout |
| Subtle cues for background tasks (5.14) | **Strong** | A thin progress rim on the collapsed island |
| Cinematic desktop mode (5.15) | = Music Mode full screen |
| Distraction-free mode for the whole desktop (5.16) | **Strong** | = Focus profile: hide widgets, quiet island, dim wallpaper |
| Contextual shortcuts without a big AI (5.17) | **Strong** | Rules + launcher learning, all local |
| Interactive desktop scenes (5.18) | = desktop sets with a visual editor (later) |
| Creator/streamer companion (5.19) | Maybe | A capture-safe mode and an OBS pill ([FEATURES › Ideas](../FEATURES.md#ideas-to-consider)) |
| A visual OS layer without replacing Windows (5.20–5.21) | **Strong**, as a direction | That is what Taskbar-free mode + one design system is |
| Ignore island conventions entirely (5.22) | Explored | Ideas that came out: the island as a "lens" you can drag over the screen to magnify; a rim that shows the day's progress; text that condenses on the glass |
| Desktop-only experiences (5.23) | **Strong** | Hover previews, four edges, multi-monitor handoff, drag-and-drop shelf, keyboard verbs, live wallpaper refraction |
| Innovative vs feature-rich (5.24) | — | Innovation = one new *interaction* people copy (like the droplet split), not more tabs |

Sources for this file: competitor READMEs ([exuupery/island](https://github.com/exuupery/island), [Jent12312/Dynamic_Glass](https://github.com/Jent12312/Dynamic_Glass), [rajsriv/dynamic-island-for-windows](https://github.com/rajsriv/dynamic-island-for-windows)); [Apple HIG: Live Activities](https://developer.apple.com/design/human-interface-guidelines/live-activities); [Open-Meteo terms](https://open-meteo.com/en/terms); [WCAG 2.2: Three flashes](https://www.w3.org/WAI/WCAG22/Understanding/three-flashes-or-below-threshold.html); earlier competitor test ([02](02-research-and-product.md)).
