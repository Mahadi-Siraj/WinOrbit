# Feature checklist

One list of what WinOrbit has and what it will get. GitHub shows the boxes as checkboxes.

**How to use it**

* `- [x]` means built and working. `- [ ]` means planned.
* When a planned feature ships, tick it (`[ ]` → `[x]`) and add the version, e.g. *(2.2)*.
* A feature that's dropped moves to **Not doing**, with the reason; or delete it if it was never more than a passing idea.
* New ideas go under **Ideas to consider** until they pass the [feature admission test](PLAYBOOK.md#feature-admission-test).
* The order of work is in [ROADMAP.md › The plan from here](ROADMAP.md#the-plan-from-here). The reasons behind big calls are in [DECISIONS.md](DECISIONS.md).

Last updated 31 December 2026. 3.2 is released; *(3.0)*, *(3.1)* and *(3.2)* mark the version a feature came in.

## Next up

### Release 3.2

- [x] Ship 3.2 (31 Dec 2026)
- [ ] Checks by hand, still open: dragging controls with a mouse, a second screen

### Release 3.1

- [x] Every file read for bugs, then the app as one whole; what was found is fixed (30 Dec 2026)
- [x] Rests while tucked away, covered by a full-screen app or with the screen off; memory given back (30 Dec 2026)
- [ ] Checks by hand, still open: dragging, Win+Shift+S, sleep, a real call, headphones
- [ ] A week of daily use without a new fault
- [x] Ship 3.1 (30 Dec 2026)

### Release 3.0

- [x] Every bug of the December review fixed, animations and controls gone through (26 Dec 2026)
- [x] Live glass drawn by the graphics card at rest: as smooth as without it on the test PC (26 Dec 2026)
- [x] Stress test before and after
- [x] Code review of everything since 2.0 *(3.1)*
- [x] The settings window no longer opens empty *(3.1)*
- [x] Release checks (26 Dec 2026)
- [x] Short launch video
- [x] Ship 3.0 (26 Dec 2026)

## Built

### Dynamic Island
- [x] Now playing with album art, an equaliser that follows the audio, seek bar and ±10 s
- [x] Classic players: VLC, foobar2000, Winamp, PotPlayer, MPC, mpv
- [x] Synced lyrics (opt-in)
- [x] Music Mode: the words full screen or in a window, twenty-two looks (Constellation, Big Word, Lines, Ember, Front Page, Slam, Terminal, Departures, Groove, Trampoline, Orbit, Warp, Tide, Acted Out, Lamplight, Drum, Room Light, Manga, Colour Comic, Night Drive, Storybook, Messages) to compare with your own song, your own picture as the background, dots that count you in after a pause, edge light, opening from the island, seek, shuffle, repeat, choice of player *(3.0)*
- [x] Album colours on the glass, and an Album rim
- [x] Liquid spring motion; Calm (default) and Lively feels *(Calm in 3.0)*
- [x] Shapes: Capsule, Rounded, Square, Notch, Drop; sizes Slim, Regular, Tall
- [x] Any screen edge; drag to move it; clicks into the centre
- [x] Moves like a drop: outline and pull at the centre, throw and glide, Centre bubble and button, a bar to carry the open panel
- [x] Glance: clock, system, status, eyes or quiet
- [x] Side bubble and two live activities at once
- [x] Choose and reorder tabs; set the open size *(3.0)*
- [x] Hides for fullscreen games, videos and slides; per-app show and hide lists
- [x] Privacy dots for the microphone, camera and location, with the app's name
- [x] Microphone pill during calls
- [x] Swipe to skip
- [x] Calendar with events, reminders and `.ics` import
- [x] Travel time on events: a countdown to the leaving time, then one card
- [x] Weather and "rain soon" (opt-in)
- [x] Focus timer, quick notes, system monitor
- [x] Your day: what you spend time on and water on one line, with goals, tasks and what is next; in step with six widgets and the launcher (opt-in) *(3.0)*
- [x] Dashboard: your day over the whole screen, with trackers of your own, a countdown to what is coming and your week *(3.0)*
- [x] One Lap: a small dot goes once round the edge of the screen in the length of a focus block, with a notch for the next event (opt-in) *(3.0)*
- [x] Clipboard history (opt-in, memory only)
- [x] Master mode: 22 sliders, a colour for each thing, saved looks and look codes
- [x] Look chosen from live pictures of your own island, with undo and compare
- [x] Finish animation, rolling numbers, and the cover growing into the player
- [x] File shelf: drop, drag out, zip, picture tools, copy text from pictures
- [x] Coding agents tab for Claude Code, Codex and your own tools (opt-in)
- [x] AI chat with a local model or your own key (opt-in) *(3.0)*
- [x] AI usage for Claude Code (opt-in) *(3.0)*
- [x] Windows notifications and a Notifications tab (opt-in) *(3.0)*

### Live activities and cards
- [x] Volume and brightness meter, charging, low battery, Energy Saver
- [x] Wi-Fi, Ethernet, Bluetooth (with battery), USB, radios, airplane mode
- [x] Caps, Num and Scroll Lock; keyboard language
- [x] Dark/light mode and night light changes
- [x] Screenshot and download cards
- [x] Timers and reminders from the launcher
- [x] Reminders stay as a small sign until answered, several at once
- [x] Cards from your scripts (opt-in pipe)
- [x] Live activities from your scripts and apps: progress, countdown, value *(3.0)* — [format](PIPE-PROTOCOL.md)

### Control Centre
- [x] 23 controls to choose from, placed and sized as you like, that switch the real setting (or open the right panel where Windows allows no switch)
- [x] Volume and brightness sliders
- [x] Volume by app and an output device switch
- [x] Phone-style layout *(3.0)*

### Screen tools
- [x] Copy text from screen (Ctrl+Alt+T) *(3.0)*
- [x] Screenshots: area, window or whole screen (Ctrl+Alt+S) *(3.0)*
- [x] Screen recording to MP4 with speaker sound *(3.0)*
- [x] Screenshot with WinOrbit (includes the island and widgets)
- [x] Game bar: CPU, GPU and RAM (Ctrl+Alt+P) *(3.0)*

### Launcher (Alt+Space)
- [x] Apps, settings, actions, recent files
- [x] Calculator, unit conversion, world time
- [x] Timers, reminders, clipboard search
- [x] Plans in plain words ("dentist fri 3pm") into the calendar
- [x] Learns your favourites, on this PC
- [x] Settings from a plain sentence, with a switch and Undo in the list for the simple ones *(3.0)*

### Widgets and desktop
- [x] 26 widgets on one grid (four sizes), glass or bare
- [x] Tidy up: one width per side of the screen, even gaps, with undo *(3.2)*
- [x] Eighteen clock styles with a live gallery; Orbit letters
- [x] Matching pieces (now playing, system, weather, recycle bin, launcher, battery, drive space, quote, music line, words)
- [x] Desktop sets: five built in, save and share `.winorbitset`
- [x] Profiles with automation (Study, Gaming, Productivity, Minimal, Night, Lo-fi)

### Glass and themes
- [x] Wallpaper-aware glass, Wallpaper Engine and Lively included
- [x] Live glass (Windows 11, opt-in)
- [x] Curved edges and the liquid lens
- [x] 13 themes and the Liquid Glass Editor
- [x] Glass strength, one slider for every look *(3.2)*
- [x] A look spreads from the click, and undo closes it again *(3.0)*
- [x] Surfaces: Glass, Gradient, Smoked, Solid, Black
- [x] Colour palettes: Catppuccin, Nord, Dracula, Tokyo Night, Gruvbox, Rosé Pine, Solarized *(3.0)*
- [x] Touch physics on switches and sliders *(3.0)*

### Windows and other apps
- [x] Windows tweaks with backup and **Revert all**
- [x] Rainmeter manager
- [x] Opt-in update check
- [x] Feedback without GitHub (email draft, Instagram, issue forms)
- [x] A star button in Settings, and one card on Home after four days, shown once

### Trust and distribution
- [x] Installer (per user, no admin) and portable zip, with SHA-256 checksums
- [x] Builds only on GitHub Actions
- [x] Zero network by default; request ledger; privacy audit
- [x] GitHub secret scanning
- [x] Microsoft Store package prepared
- [ ] Microsoft Store listing live (needs a Partner Center account)
- [x] winget package merged (30 Dec 2026, version 2.0.0)
- [ ] winget package updated to 3.2.0 (sent 31 Dec 2026, waiting for Microsoft)
- [ ] Code signing for the GitHub builds (SignPath application)
- [ ] Releases only from a tag, with an approval click

## Planned

### Quality and reach
- [ ] Test on a laptop (battery, laptop brightness)
- [ ] Test on several monitors with mixed scaling
- [ ] Test in a Windows 10 virtual machine
- [ ] Beta testers
- [ ] Performance budgets and a check that catches regressions
- [ ] Accessibility pass (keyboard, screen reader, contrast) (started 16 Dec 2026: every settings row's slider, drop-down, text box and switch now carries its row's label as its screen-reader name and the description as help text; picture cards, profile buttons, app-launcher buttons and the AI chat send button are named. The island's Control Centre tiles and round Wi-Fi/Bluetooth buttons now read as on/off switches, and the volume and brightness pills as sliders Narrator can set. Text contrast fixed: hints and captions were below 4.5:1 (3.2:1 in light), and colour-scheme looks now raise faint text and status colours as far as 4.5:1 needs, tested for every look. Keyboard checked with UI Automation: all 576 enabled controls on the 11 settings pages can be reached with Tab; only the window's Minimise/Maximise/Close are left out, as on Windows' own title bars. Still to do: a walk-through with Narrator by a person)
- [x] Safe mode (start with extras off after a crash)
- [x] No silent `catch {}` blocks (finished 25 Dec 2026: one that could hide a real fault logs through `Log.WarnOnce`, and every other one says beside it why it stays quiet)
- [ ] ARM64 build

### Features
- [ ] Music Mode presets
- [x] Media: playback speed, where the player allows it *(3.0)*
- [x] Media: hide media from chosen apps
- [x] Media: a progress line that shows how loud the song was where you have heard it
- [x] Microphone mute shortcut, with the call's length in the pill *(3.0)*
- [x] Option to keep the island behind maximised windows *(3.0: Make way for windows)*
- [ ] Island follows the pointer between monitors
- [x] WinOrbit in more languages: Spanish, French, German and Brazilian Portuguese *(3.0)*
- [ ] Languages written from right to left, and Asian scripts
- [ ] Launcher commands in the chosen language

## Waiting on the owner
- [ ] Replace Windows' own volume and brightness pop-up (recommendation: leave it; see [DECISIONS.md](DECISIONS.md))

## Ideas to consider
- [ ] OBS recording pill (OBS's own local WebSocket, opt-in)
- [ ] Translate selected text (needs an online service; through the network gate)
- [ ] A button that copies a verification code from a notification (needs its own privacy review)
- [ ] QR codes in copy-text (needs a decoder written from scratch: no packages)

## Research candidates (15 Dec 2026)

Everything worth implementing later that came out of the Feature, UI/UX & Design Research Inventory, the three new competitors and the inspiration research. **An open box is neither approved nor built.** Each item still has to pass the [feature admission test](PLAYBOOK.md#feature-admission-test) and the [scoring card](research/14-feature-decisions-and-inventory.md#74-feature-comparison-framework); the owner asked for everything with even a tiny benefit to be listed, so some are small. The link after each group is where the reasoning is.

### Island look and motion — [10](research/10-island-motion-and-glass.md)
- [ ] Collapsed default: the time plus two optional glance slots (left/right)
- [ ] Hover peek: a small preview after 250 ms, full open only on click (option: hover-to-open with a delay)
- [ ] Shared-element morph: album art flies from the pill into the expanded view and Music Mode
- [x] Content condenses onto the glass (blur → sharp) when it changes *(3.0, with the Calm feel)*
- [ ] Closing at about 70 % of the opening time
- [ ] Rolling digits for clocks (timers, calls, your day and percentages have them)
- [ ] Adaptive glass opacity that keeps text at 4.5:1 contrast on any wallpaper
- [ ] Light-facing rim highlight on the lens; subtle colour dispersion at the rim (option)
- [ ] No-wallpaper fallback (flat black/white desktops still look like glass)
- [ ] Matte material (frosted, no refraction)
- [ ] Activity categories with their own motion and colour (media, system, alert, progress, agent)
- [ ] Agent "working": a dot circling the rim
- [x] Agent "waiting": the orange rim breathes
- [x] Drag swell: the shelf reaches for a file held over it, makes room for it and swallows it
- [x] Drop tiles: zip, smaller copy or copy text by letting go on a tile, with progress, Cancel and a result card you can drag out *(3.0)*
- [x] Held card: what you drag off the shelf hangs from the pointer and swings; it settles where it is taken, or flies home
- [x] Rain on the glass while it's raining, or always (opt-in) *(3.0)*
- [x] Snow in the island like a snow globe, with the weather or always (opt-in) *(3.0)*
- [x] A "day ring" on the rim showing how much of the day has passed *(3.0)*
- [x] Island as a movable magnifying lens
- [ ] Reserve a strip so maximised windows don't go under the island (option)

### Music Mode — [11](research/11-music-mode.md)
- [x] Music Mode as a full-screen or windowed scene, opened by clicking the art or with a shortcut you choose *(3.0)*
- [ ] Presets, first two: **Album Glow** (default) and **Minimal Mono** (big clock, low power)
- [x] **Constellation** lyrics (a star per word, a seeded shape per line) *(3.0)*
- [ ] Prototype: **Ink** liquid colour background reacting to bass and to phrases arriving
- [x] **Orbit** lyrics (the line circles the cover)
- [ ] Aurora background (may merge with Ink)
- [ ] Layouts: Lyrics, Artwork, Visual, Clock & music; landscape, portrait and ultrawide variants
- [x] Controls that appear on mouse move and hide after 3 s; full keyboard control *(3.0)*
- [ ] Clean view and a "Clean screenshot" button (Music Mode window only)
- [x] Words that fall and pile up on pause, and fly back on play *(3.0)*
- [x] Paused state that still looks good; instrumental layout for songs without lyrics *(3.0)*
- [ ] Intensity slider (Off / Subtle / Full) and Liquid intensity slider
- [ ] Rise / Drift / Wave word entrances; heavier weight on louder sections (variable font)
- [x] Echo for repeated words ("oh, oh, oh") in Lines and Big Word *(3.0)*
- [x] **Big Word** lyrics: one huge word at a time *(3.0)*
- [x] **C** jumps to the next chorus, with marks under the position bar *(3.0)*
- [x] Edge light in the cover's colours, brighter with the music, never flashing *(3.0)*
- [x] The same shapes as a visualizer round the edge: Glow, Visualizer, both or off *(3.1)*
- [x] Lite mode, by itself on battery, weak graphics and while another app fills a screen *(3.0)*
- [ ] Whole-line reveal for fast songs, automatically
- [x] Lyrics offset per track (±5 s), remembered *(3.0)*
- [x] Import `.lrc` files; word timing from enhanced LRC; "estimated" label otherwise *(3.0)*
- [x] "Wrong lyrics?" button: next match, offset, or hide for this song
- [ ] Translation line from the user's own file
- [ ] Background and duet vocals when the lyric file marks them
- [ ] Tap-to-sync lyric editor (later)
- [ ] Soften explicit words (option, no guarantee)
- [ ] Backgrounds: album art (default), wallpaper snapshot, image, MP4, colour, gradient; blur/brightness/saturation/speed sliders
- [x] Generated cover for songs without art (gradient + title)
- [x] Vinyl art style that rotates slowly: the Record style of Now playing, turned by hand to seek *(3.0)*
- [ ] Ring visualiser around the art; music line as the Minimal visualiser
- [ ] "Glass ripple" visualiser (the lens ripples with the music)
- [ ] Film grain and letterboxing in cinematic presets
- [x] OLED care *(3.0)*: the clock and the song move a few pixels every minute
- [ ] OLED care: dim after 10 min
- [x] Start after N idle minutes while music plays *(3.0)*: "When I step away", off by default
- [ ] Choose the Music Mode monitor; TVs work as displays
- [ ] Shareable preset files; duplicate-and-edit custom presets; animated previews
- [x] Words: a lyrics widget for the desktop *(3.0)*
- [ ] Album art widget

### Design system, Settings and onboarding — [12 §30–35](research/12-design-activities-controls-widgets.md#30-a-premium-design-system)
- [ ] Spacing scale (4, 8, 12, 16, 24, 32, 48) and radius family (6/8/12/16/20) in DESIGN-SYSTEM.md
- [ ] Nested-radius rule (inner = outer − padding); remove nested cards
- [ ] Five type sizes only; tabular digits everywhere numbers update
- [ ] Icons: outline at rest, filled when active; WinOrbit-only icons drawn on Fluent's grid
- [ ] Small animated icon set (play/pause, mute, check, Wi-Fi connecting)
- [ ] Icon audit with `/winorbit-ui-check`
- [ ] Curate themes into 6–8 families (Minimal, Midnight, Mono, Soft, Neon, Productive)
- [ ] Live contrast warning in the Liquid Glass Editor
- [ ] Settings sidebar by intention: Home, Island, Look, Music, Desktop, Controls & shortcuts, Activities, Privacy, Advanced, About
- [ ] Settings Home: live preview, current profile, three sets, two relevant suggestions
- [ ] Simple settings as a genuinely shorter page set
- [ ] Ctrl+Z for appearance changes; hold-to-compare before/after
- [x] Settings search highlights the setting; Ctrl+F focuses search
- [ ] "Needs Windows 11" style explanations on unavailable settings
- [ ] Desktop page as a canvas: drag widgets on a scaled screen preview
- [x] Onboarding: meet your island, visual choices, a tour that can be shown again *(3.0)*
- [ ] One-time contextual tips (first music, first file drag, first fullscreen game)

### Live activities and notifications — [12 §36–39](research/12-design-activities-controls-widgets.md#36-existing-live-activities)
- [ ] Num/Scroll Lock cards off by default; theme-change cards off by default
- [x] Low battery escalation at 20 / 10 / 5 % *(3.0)*
- [ ] Ethernet speed; Wi-Fi quality text only when poor
- [ ] Keyboard language as a two-letter code, full name on hover
- [ ] Per-activity duration (Short / Normal / Long)
- [x] "No internet" and "Back online" cards while the network stays connected *(3.0)*
- [ ] Mic mute activity; VPN connected card
- [ ] Xbox controller battery; Bluetooth LE battery for mice, keyboards, headphones
- [x] A card, once, when a drive is almost full or Windows waits for a restart *(3.0)*
- [ ] Steam download progress from local files (research)
- [ ] Ready-made pipe snippets for Claude Code hooks, Codex, Aider, opencode, `dotnet test`, npm
- [ ] Activity queue: one primary, two side bubbles, "+N" for the rest; scroll to cycle
- [ ] Brief cards overlay music for 3 s, then music returns
- [ ] User-ordered priority categories; profiles can override
- [x] Notifications from the same chat share one card with a counter, and one row in the tab *(3.0)*
- [ ] Notification history (local, opt-in, 1 h / 24 h / 7 days)
- [ ] Hide notification text while sharing the screen
- [x] Per-app mute; quiet for a while (right-click the island)
- [ ] Check notifications on the Store (MSIX) build with package identity

### Control Centre and quick controls — [12 §40–42](research/12-design-activities-controls-widgets.md#40-control-centre)
- [x] One framed, frosted pane with everything on one grid; switches that are on are white with a coloured icon, own colours as a choice *(3.2; 3.1 had separate pieces of glass)*
- [x] Four shapes for every control: dot, pill, upright, block; three lengths or upright for the sliders *(3.2)*
- [x] Fit into 2 or 3 rows, a panel only as tall as its rows, and all text off *(3.2)*
- [ ] "↗" on tiles that only open Settings
- [x] Now playing in the Control Centre, as a block, a pill or a dot
- [x] Edit mode on the island itself: move, resize, add, remove, undo *(3.2)*
- [x] Hotkey for the Control Centre (rebindable, none by default) *(3.0)*
- [x] Microphone selector beside the output one; a mute goes along to the next microphone *(3.0)*
- [ ] Projection mode button (Win+P panel)
- [ ] Connect/disconnect paired Bluetooth audio devices
- [ ] Wi-Fi network list
- [x] Timer tile; lock and display-off tiles; choose which eight tiles show *(3.0)*
- [x] Shutdown, restart, sleep, sign out with press-twice confirmation, and screen off (launcher)
- [x] Lock and screen off as Control Centre tiles too (restart, shut down and sign out stay in the launcher, where they ask twice)
- [x] Profile switcher tile (**Profile**, not shown at first) *(3.0)*
- [ ] Mic and speaker test (level meter + test tone)
- [x] Scroll on island = volume, Shift+scroll = brightness, Ctrl+scroll = current app's volume *(3.0)*
- [x] Option to show nothing on volume changes (**Volume and brightness meter** off)
- [x] The volume pill shows which output is playing (headphones, screen or speakers) when there are several *(3.0)*

### Widgets, clocks and desktop — [12 §43–47](research/12-design-activities-controls-widgets.md#43-widgets)
- [ ] Widget edit mode (right-click → Edit widgets), group move, gallery
- [ ] Click a widget to open its detail panel with the same spring
- [ ] Widgets return to their monitor when it reconnects
- [ ] Curate clocks to 8–10 visible, the rest under "More styles"
- [x] Liquid clock *(3.0: the Water style; numerals that fill with the hour and answer to the pointer)*
- [ ] Clock extras: greeting, time-of-day colour, one secondary line (event, weather or prayer)
- [x] Sun widget: a year of light over your place, sunrise and sunset of any day, launcher answers *(3.0)*
- [x] Agenda widget: what is next as tickets whose stub tears off when it starts *(3.0)*
- [ ] New widgets: Devices, Day progress, Sticky note, Shortcuts
- [x] Photo pile widget *(3.0: prints you click through, "on this day" first)*
- [x] Countdown widget (exam/deadline) and `days until …` in the launcher
- [ ] Desktop sets: Minimal Pro, Late Night, Terminal, Mono Luxe, Soft Ambient, Music Desk
- [ ] Full-screen live preview before applying a set; one coordinated 600 ms change
- [ ] Time-of-day variants of a set
- [x] Wallpaper tab on the island: folder thumbnails, previous/shuffle/next (or the Windows slideshow), one screen or all, undo (off by default)
- [ ] Wallpaper per profile and per time of day (Windows' wallpaper API)
- [ ] Dim the wallpaper only (darkened copy) in Focus and Night
- [x] Ambient sounds for Focus: rain, sea, fire and a deep hum, made while they play (opt-in) *(3.0)*
- [x] Sleep timer that pauses any player *(3.0)*

### Music player — [12 §48](research/12-design-activities-controls-widgets.md#48-the-standard-music-player)
- [ ] Larger art in the expanded panel
- [x] Click the time to see how much is left *(3.0)*
- [x] Podcast controls: 15 s back, 30 s ahead, playback speed, and words for them in the launcher *(3.0)*
- [ ] Compact layout for video sessions
- [x] Five shapes beside the song (Bars, Mirror, Dots, Wave, Liquid): bass, voice and treble move on their own, in the cover's colours *(3.1)*
- [x] "Now playing" card when the song changes while collapsed
- [ ] Local "recently played" (opt-in)

### Launcher, clipboard and shelf — [13 §50–51](research/13-modes-ai-devices-edge-cases.md#50-the-launcher)
- [x] File search through the Windows Search index
- [ ] Every WinOrbit setting and action searchable (command palette)
- [x] Verbs: "timer 10m tea", "dark", "mute", "music mode", "profile study", "brightness 50", "volume 40", "louder", "spotify 30%", "next song" *(3.0)*
- [x] Custom commands: words of your own that open apps, files, folders, sites and the launcher's own phrases, several at once *(3.0)*
- [x] Result actions: open folder, run as admin, copy path; image thumbnails *(3.0)*
- [x] Time-of-day suggestions from local counts, under what is going on right now (next event, timer, new download, copied link, paused song)
- [x] Open the launcher from the island (the island stretches into the search bar) *(3.0)*
- [x] What's wrong: type `no sound`, `no internet`, `pc slow` or `disk full` and get what is really the matter, with the fix on Enter
- [ ] Clipboard: pinned items saved after consent; snippets list; skip chosen apps; blur codes and keys until hovered
- [x] Clipboard auto-expiry (1, 8 or 24 h; off by default, so nobody's history shrinks by surprise); clear on lock (option)
- [ ] Shelf: stacked pile that fans out; tiny thumbnail in the collapsed island; pin open; screenshots land on the shelf (option)
- [ ] Focus-safe paste (paste at the caret without stealing focus), as Island does

### Modes and context — [13 §52–57](research/13-modes-ai-devices-edge-cases.md#52-focus-mode)
- [ ] Focus profile: quiet island, timer as glance, rim fills with time, held cards shown as one summary at the end
- [ ] Pomodoro, countdown, open-ended; task name in the pill
- [x] Daily focus total and a 7-day chart (local, no streaks) *(3.0)*
- [x] Warn when a calendar event starts before a focus session ends
- [ ] Gaming profile: hidden or minimal pill, only calls/battery/music
- [ ] Optional local playtime per game
- [x] FAQ entry: why WinOrbit is anti-cheat safe
- [ ] Merge profiles to Focus/Study, Gaming, Night, Minimal (+ custom)
- [ ] Night profile: dimmer glass, Calm motion, warmer accent, fewer cards
- [x] Ambient view without music: the Skylight, the real sky over your town with a big clock
- [x] Meeting quiet mode when an app uses the microphone (**Quiet during calls**, off by default) *(3.0)*
- [ ] Restore each monitor arrangement's widget layout
- [x] Every automatic switch says why, with a button to go back; one switch to disable all automation *(3.0)*
- [ ] Profile triggers: app, schedule, power, monitor count, headphones

### Agents, AI and extensions — [13 §58–60](research/13-modes-ai-devices-edge-cases.md#58-coding-agents)
- [x] A button on an agent brings its window to the front
- [ ] Distinct done/failed build cards with the failing step
- [ ] Agents widget mirroring the tab
- [ ] AI usage warning card at 80 %, labelled as an estimate for plan limits
- [ ] Usage for other tools that keep local logs (Codex, …)
- [ ] Approve agent prompts from the island: **only** via documented hooks, full command shown, off by default (research; risky)
- [ ] Declarative extensions: JSON launcher commands, Control Centre tiles, island tabs and widgets drawn with WinOrbit's own components
- [ ] Approval per extension that runs a command; show what it runs and its last run
- [ ] One local library for themes, sets, presets and extensions

### Weather, prayer times, devices — [13 §61–63](research/13-modes-ai-devices-edge-cases.md#61-weather)
- [x] **Weather attribution line** ("Weather data by Open-Meteo.com", CC BY 4.0), in the weather page and About
- [x] Hourly line graph, 7-day forecast, wind, humidity, sunrise/sunset
- [ ] Several saved cities
- [x] Sky-gradient weather panel, following the hour looked at
- [ ] Animated weather icons (static with Reduced Motion)
- [x] Add-ons: extras not everybody wants are hidden everywhere until switched on; Prayer times is the first *(3.0)*
- [x] Prayer times module: calculated offline (no packages), methods and corrections, next-prayer glance, day widget with the sun's path, card at prayer time, launcher, Umm al-Qura's Ramadan Isha, Hijri date line
- [ ] Prayer times: a sound of the user's own at prayer time
- [x] World clock rows with day/night shading
- [x] Moon widget: the real phase drawn offline, the month ahead, launcher answers
- [ ] A "second city" glance
- [ ] Devices view: Bluetooth devices by type with battery where reported, rename devices
- [ ] External drives with free space and safe eject; monitor list with resolution and refresh rate

### Fullscreen, input and accessibility — [13 §64–66](research/13-modes-ai-devices-edge-cases.md#64-fullscreen-visibility-and-screen-space)
- [ ] Optional 4 px edge handle; push against the edge for 300 ms to reveal
- [x] Hide when a window reaches the pill *(3.0: Make way for windows)*
- [ ] Laptop defaults: Slim, battery glance, effects lower on battery
- [x] Middle-click play/pause
- [x] Right-click menu with quiet and hide for a while; one line at the end says what was held *(3.0)* (through mode: below)
- [ ] Click-through ("through") mode
- [x] Ignore the wheel for 300 ms after the pointer arrives
- [ ] Rebindable shortcut for through mode (Music Mode, mic mute and the Control Centre have theirs)
- [ ] Animated gesture diagrams in Settings; each gesture can be turned off
- [ ] Separate switches for spring overshoot and pulsing effects
- [ ] Text scales with Windows' text size; the island grows in height
- [ ] Colour-blind-safe status pairs (blue/orange)
- [ ] Readability-first lyric mode
- [ ] Hot corners (optional)

### Performance as a feature — [13 §67](research/13-modes-ai-devices-edge-cases.md#67-performance-as-part-of-the-experience)
- [x] Visual quality: Light / Balanced / Full, picked for this PC or by you *(3.0)*
- [ ] Measured cost shown next to expensive options
- [ ] "What's using resources" panel
- [ ] "Reduce effects" in the Control Centre and tray
- [x] Live glass updates less when the background is still, when only something away from the glass moves, and not at all behind a window (29 Dec 2026)
- [ ] Visualiser frame cap (30/60)

### Small utilities — [14 §71](research/14-feature-decisions-and-inventory.md#71-utility-candidates)
- [x] Colour picker *(3.0)*: a glass drop that magnifies, keeps up to eight colours, HEX, RGB or HSL, and says how well two colours read together
- [x] Screenshot annotation *(3.0)*: arrows, boxes, pen, marker, numbers, text, glass that really hides, and one button that finds private details
- [ ] PC health card: disk space, uptime, battery health, pending restart
- [ ] Network details (adapter, IP, gateway, DNS) shown locally
- [x] "Open these apps in these positions" as a launcher command *(3.0)*: `save desk study`, then `desk study`, with a map that fills in as the windows land
- [ ] Small milestone moments (first focus week): a quiet check, no confetti

### Curate existing features — [14 §68](research/14-feature-decisions-and-inventory.md#68-existing-features-keep-redesign-merge-or-remove)
- [ ] Neutral rim by default; Prism/Aurora as options
- [ ] Eyes glance demoted to an optional character
- [ ] Rainmeter manager and tweaks moved under Advanced
- [ ] System glance: one metric per slot
- [ ] Lo-fi and Ambient become Music Mode presets

**Competitor pressure on "Not doing":** phone ↔ PC transfer by QR is now in Island, Dynamic Glass and at least five earlier competitors. The reason for not doing it (a network port open on the LAN) still stands; revisit only with a design that opens nothing by default and asks every time.

## Not doing

Reasons in [DECISIONS.md](DECISIONS.md).

- Taskbar styling or transparency through Explorer (needs code injected into Explorer)
- A dock, or a taskbar-free mode built round one (dropped 24 Dec 2026): Windows' taskbar can be hidden but not removed, so both would want the same edge. Hiding the taskbar stays in Tweaks › *Automatically hide the taskbar*
- FPS in the game bar (needs code inside the game or admin)
- Phone ↔ PC transfer by QR code
- Live radio
- Song recognition, Discord call controls, a web drawer, a built-in Rainmeter engine
- Desktop pets on by default
- AI that's on by default or needs a WinOrbit account
