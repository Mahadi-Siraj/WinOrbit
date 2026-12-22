# Parts XVII–XX: existing features, the candidate inventory, reference research, and how to decide

Answers to topics 68–76 of the Feature, UI/UX & Design Research Inventory (15 December 2026). Labels are explained in [README.md](README.md). Verdicts are recommendations for the owner, not decisions: decisions go into [DECISIONS.md](../DECISIONS.md), and accepted candidates into [FEATURES.md](../FEATURES.md).

---

## 68. Existing features: keep, redesign, merge or remove

Verdicts: **Keep** (as is), **Refine** (same idea, better execution), **Grow** (make it bigger), **Merge**, **Demote** (keep, but move out of the way), **Remove**.

| Feature | Question | Verdict | Why |
|---|---|---|---|
| Dynamic Island | Redesign or refine? | **Refine** | The core is right. Add the shared-element art morph, hover peek, two glance slots, adaptive opacity |
| Liquid lens | Convincing enough? | **Keep**, refine rim | Strongest visual. Add a light-facing rim highlight and a no-wallpaper fallback |
| Live glass | Worth its complexity? | **Keep opt-in** | It matters only over moving wallpapers; lower its update rate when the background is still |
| Spring animations | Premium or bouncy? | **Keep** | Calm is ≤ 2 % overshoot already ([03 §24](03-design-and-music.md#24-motion-design-and-animation-engineering)) |
| Five shapes | Meaningful variety? | **Keep** | Capsule, Notch and Drop are distinct; Rounded vs Square are close but cheap to keep |
| Coloured rims | Enhance or excess? | **Demote** | Neutral rim by default; Prism/Aurora as options |
| Album colours | Whole desktop? | **Grow** inside Music Mode only | Desktop-wide colour shifts while working are distracting |
| Eyes glance | Charm or gimmick? | **Demote** | Optional character; not in screenshots |
| Quiet glance | Default? | **Keep as option** | Default should be the time (new users read an empty pill as broken) |
| System glance | Big enough? | **Refine** | One metric per slot (CPU *or* RAM), not a cramped row |
| Status glance | Replace tray? | **Grow** | Core of Taskbar-free mode: clock, Wi-Fi, battery, volume |
| Media controls | Competitive? | **Refine** | Art morph, mini equaliser styles, podcast controls |
| Synced lyrics | Evolve into Music Mode? | **Grow** | The music view is Music Mode's first step |
| Music line | Part of visualisation? | **Grow** | Becomes the Minimal preset's visualiser and a widget |
| Control Centre | Best model? | **Refine** | Two tile sizes, "↗" for shortcut tiles, now-playing row, edit mode |
| App volume | From the collapsed island? | **Grow** | Ctrl+scroll on the island adjusts the active app |
| Output switching | Mini interface? | **Keep** | Already one click; show device battery |
| Clipboard history | Convenient enough? | **Refine** | Pins saved with consent, snippets, blur codes |
| File shelf | Signature? | **Grow** | Drag-near swell, stacked pile, screenshot landing |
| Launcher | Compete? | **Grow** | Files via the Windows index, WinOrbit settings, custom commands |
| Calendar | Agenda? | **Grow** | Agenda view, next-event glance, subscribed `.ics` URLs |
| Weather | Refine visuals? | **Refine** | Sky gradients, hourly line, attribution line |
| Notes | Desktop notes? | **Grow a little** | Pin a note as a sticky widget; checklists |
| Tasks | Appropriate? | **Keep small** | Capture only; no projects |
| Focus timer | Immersive Focus Mode? | **Grow** | Focus profile ([13 §52](13-modes-ai-devices-edge-cases.md#52-focus-mode)) |
| Privacy dots | Trustworthy? | **Keep**, make camera more visible | Always say "supplementary": Windows' own indicator is the authority |
| Device notifications | Unified devices? | **Grow** | Devices view |
| Side bubbles | Multi-activity system? | **Grow** | Queue with "+N", scroll to cycle ([12 §38](12-design-activities-controls-widgets.md#38-several-activities-at-once)) |
| Coding agents | Developer experience? | **Grow** | Click to return to the terminal, build snippets |
| Script cards | Enough extensibility? | **Grow** | Declarative tabs/tiles/commands ([13 §60](13-modes-ai-devices-edge-cases.md#60-plugins-and-user-made-features)) |
| 13 widgets | Daily utility? | **Curate** | Add agenda, countdown, devices, lyrics strip; retire the weakest |
| 17 clocks | Distinctive? | **Curate** to 8–10 visible | Rest under "More styles" |
| 13 themes | Curate or expand? | **Curate** to 6–8 in families | Palettes cover colour variety |
| Desktop sets | Primary feature? | **Grow** | With Taskbar-free mode, the marketing story |
| Profiles | Different enough? | **Merge** | Focus/Study, Gaming, Night, Minimal + custom |
| Rainmeter manager | Prominent? | **Demote** | Keep under Desktop › Advanced |
| Windows tweaks | Appropriate? | **Keep, demote** | Useful, reversible, documented; but not part of the product's identity. The taskbar auto-hide moves into Taskbar-free mode |
| Screenshot feature | Visual sharing? | **Refine** | Clean capture of WinOrbit-only windows, shelf landing |
| Simple settings | Simplifies? | **Redesign** | A genuinely shorter page set ([12 §34](12-design-activities-controls-widgets.md#34-settings)) |
| Onboarding | Premium first impression? | **Redesign** | Island first, three visual questions, try-it steps ([12 §35](12-design-activities-controls-widgets.md#35-first-launch-and-onboarding)) |

**Nothing should be removed outright.** Each item either serves users or costs nothing when off; the problem is presentation, not existence.

## 69. Candidate signature features

| Candidate | Verdict | Condition to approve |
|---|---|---|
| Constellation Lyrics | **Prototype** | Readable at 2 m, < 3 % CPU, owner + 3 friends prefer it over Album Glow for at least some songs |
| Liquid Lyrics | **Prototype as a background** | Words stay calm; liquid only behind them ([11 §19](11-music-mode.md#19-liquid-lyrics-and-colour-pushing)) |
| Orbital Lyrics | **Prototype** | Fits the name; must stay readable |
| Cinematic Music Mode | **Build** | Full screen + window; it's the Music Mode itself |
| Reactive Desktop | **Later** | Only inside a desktop set, off by default |
| Adaptive Island | **Build**, as visible rules | Profiles + rules + undo |
| Liquid Bubble Merging | **Have it**; extend to merged notifications | |
| Dynamic Desktop Scenes | **Grow desktop sets** | Time-of-day variants |
| Album Atmosphere | = Music Mode's Album Glow | |
| One-click Desktop Transformation | **Build** | Previews + one coordinated transition |
| Intelligent Activity Queue | **Build** | One primary, two secondaries, "+N" |
| Interactive Device Hub | **Build** | Devices view with honest battery data |
| Personal Status Hub | = Status glance + Taskbar-free mode | |
| Visual Focus Mode | **Build** | Focus profile |
| Universal Quick Actions | **Build** | Launcher verbs + Control Centre |

## 70. Visual and decorative candidates

| Idea | Verdict |
|---|---|
| Depth parallax (70.01) | Only in Music Mode (art vs background), ≤ 6 ep |
| Cursor-reactive lighting, pointer-following reflections (70.02, 70.10) | On the island rim while hovered, nowhere else |
| Ripple on interaction (70.03) | Island only, on click, subtle |
| Morphing numbers (70.04) | **Yes**: clocks and timers (rolling digits) |
| Animated gradient borders (70.05) | No: reads as "RGB software" |
| Particles around activities, orbital indicators (70.06–70.07) | Orbital indicator for agent "working": yes (a dot circling the rim). Particles: no |
| Holographic surfaces (70.08) | No |
| Animated shadows (70.09) | No |
| Liquid transition between themes (70.11) | Maybe: a 600 ms liquid wipe for desktop-set changes only |
| Screen-edge visualiser (70.12) | Music Mode only |
| Animated desktop typography (70.13) | Clocks only |
| Album-art particles (70.14) | No |
| Letterboxing, film grain (70.15–70.16) | Yes as options in cinematic presets (grain also hides gradient banding) |
| Geometric backgrounds (70.17) | No |
| Transitions spreading between widgets, coordinated desktop opening (70.18–70.19) | Yes for desktop-set changes (widgets appear in a 30 ms stagger) |
| Milestone celebrations (70.20) | Small and rare (first focus week, 100th shelf drop): a quiet check, no confetti |
| **Improves quality (70.21)** | Morphing numbers, rim light, art morph, stagger on set changes |
| **Overdesigned (70.22)** | Particles, holographic surfaces, animated gradients, everything glowing at once |

## 71. Utility candidates

| Utility | Verdict | Note |
|---|---|---|
| Text translation (71.01) | Idea (needs an online service; through the network gate) | Already in FEATURES › Ideas |
| Dictionary (71.02) | Maybe: offline WordNet-style data is large; online lookup through the gate | Low priority |
| Colour picker (71.03) | **Yes** | Local, small; Island and NotchX have it |
| Text from screenshots (71.04) | Have it (copy text) | |
| Screenshot annotation (71.05) | **Yes**: arrows, boxes, blur, text | Island has it; blur for private data is the key feature |
| Screen ruler (71.06) | No (PowerToys has one) | |
| Screen recording control (71.07) | Have it | |
| Window arrangement, workspace presets (71.08–71.09) | Maybe: "open these apps in these positions" as a launcher command; Windows Snap layouts cover most | |
| Recent app switching (71.10) | No (Alt+Tab) | With Taskbar-free mode, the dock covers it |
| Mic and speaker test (71.11–71.12) | **Yes**: a level meter and a test tone in the audio detail view | Cheap and genuinely handy before calls |
| Network diagnostics, speed indicator (71.13–71.14) | Diagnostics: show adapter, IP, gateway, DNS locally, plus "Open Windows troubleshooter". Speed test: no (heavy traffic to a third party) | |
| Download dashboard (71.15) | No (no reliable data) | |
| System health, storage overview (71.16–71.17) | **Yes**: one "PC health" card (disk space, uptime, battery health from Windows' report, pending restart) | Local |
| Shortcuts for Windows actions, hot corners (71.18, 71.21) | Shortcuts: yes via custom commands. Hot corners: **yes, optional** (Mac users ask for them; pointer-edge detection is already in the app) | |
| App groups, favourites dashboard (71.19–71.20) | Via launcher commands and the shortcuts widget | |
| Command palette for all of WinOrbit (71.22) | **Yes**: the launcher, with every WinOrbit action and setting searchable | |
| Troubleshooting shortcuts (71.23) | Yes: launcher results for common fixes (sound, network, Bluetooth troubleshooters) | |
| **Reduce daily friction (71.24)** | Command palette, mic test, colour picker, annotation, hot corners | |
| **Leave to specialists (71.25)** | Rulers, speed tests, window managers, full dictionaries | |

## 72. Extracting features from every reel and post

**Status (22 Dec 2026).** The owner's private collection of inspiration clips is analysed in a separate read-only session ([method](#how-the-reel-research-is-done)): 359 clips and posts, every one with a record (three are no longer available and are marked unreadable). What it changes is summarised in [ROADMAP › What the research says](../ROADMAP.md#what-the-research-says); the full summary was written on 22 Dec 2026 and stays local. Results stay on the owner's PC (other people's videos are never published).

### How the reel research is done

For each reel, the 30 questions in topic 72 reduce to one record:

| Field | Questions |
|---|---|
| App, feature shown, problem solved | 72.01–72.04 |
| Colours, type, proportions, hierarchy, material | 72.05–72.09 |
| Motion: techniques, speed (measured from frames), response to input | 72.10–72.12 |
| Real app vs edit: effects that can't be in the app (camera moves, speed ramps, cuts on beats, glows outside the window) | 72.13–72.14 |
| Before/after context | 72.15–72.16 |
| Caption, comments: praise, criticism, requests | 72.17–72.21 |
| Gap vs WinOrbit, better version, combination, original alternative | 72.22–72.26 |
| Principle extracted, useful outside the demo?, verdict (implement / adapt / research / reject), new questions | 72.27–72.30 |

**Frame quality rule (owner's instruction, 15 Dec).** From each moment keep only the sharpest frame: score frames by edge variance and discard motion-blurred ones (the same method used in this round's competitor capture).

**Telling the app from the edit (72.13–72.14) [Inference].** Signs of editing: motion that continues outside the app window, camera zooms and tilts, speed ramps, cuts on the beat, lens flares, text that appears in a different font from the app's own, and "perfect" timing that repeats exactly across reels. Constellation lyric reels are almost certainly After Effects/Rive edits ([03 §28](03-design-and-music.md#28-constellation-style-lyric-visualisers)).

## 73. The music reference collection

* **Dark rooms and night setups (73.01–73.02) [Inference].** Contrast. A dark room makes the screen the only light source, so colours look saturated and the screen glows on camera. **Much of the appeal is the environment**: the same app in a bright room looks ordinary. Music Mode should therefore default to dark scenes and high contrast so it photographs well anywhere.
* **Large clocks, compact art (73.03–73.04).** The clock is the anchor that makes it read as a "setup" rather than a player; compact art keeps the composition airy and lets the lyrics be the moving part.
* **Why constellations attract (73.05–73.06).** Lines between words create *structure*; the eye follows connections, and the growing shape rewards watching. Ordinary lyrics have no memory; constellations do.
* **Sparse vs dense (73.07).** Sparse layouts look premium and work for slow songs; dense layouts look busy and only work for short, punchy lyrics.
* **Most refined, best type, colour, movement, paused (73.08–73.12).** Answering these per reel is the job of that local analysis (results stay local). The emerging pattern so far: thin lines, few words on screen, one bright word, a single accent colour taken from the art, slow drift, and a composition that still looks good when frozen. The final pass over the collection confirms it and adds: lyric styles change with the song (one huge word, a stacked karaoke block, a ring of words, a quiet serif look), fast passages stack words instead of speeding the animation up, an edge glow tinted by the album art is the most repeated companion effect, and viewers' first question is always whether it is free and which systems it runs on.
* **Wallpaper dependence (73.13–73.14).** Many references depend on a hand-picked anime or night-city wallpaper; with a busy or bright user wallpaper they fall apart. That's why Music Mode's default background is the album art, not the wallpaper.
* **Genres (73.15–73.16).** Line view and Album Glow work for every genre; constellations and Ink suit slow and atmospheric songs; fast rap needs whole-line reveal.
* **Repeated vs rare effects (73.17–73.19).** Repeated: blurred art backgrounds, big clocks, glowing current word, thin connecting lines. These become standard options. Rare and worth owning: liquid colour reacting to words, words orbiting art, lyrics condensing on glass.
* **Not yet seen anywhere (73.20).** Lyrics seen *through* a refractive lens: the island's glass sliding over the composition and bending it. Nobody can copy it without the lens.
* **One coherent experience (73.21–73.22).** Yes: **album-derived atmosphere (background) + liquid colour (motion) + constellation or line lyrics (words) + glass (material)**, all from one engine with presets. That's the WinOrbit interpretation of the whole collection, not of any single reel.

## 74. Feature comparison framework

**A scoring card for every candidate (74, dimensions table) [Inference].** Score 0–3 on each dimension; a candidate needs **≥ 30 of 48** and no 0 on Privacy, Reliability or Maintainability to be built.

| Dimension | 0 | 3 |
|---|---|---|
| User value | Nobody needs it | Daily job for most users |
| Visual value | Makes it worse | Makes screenshots better |
| Originality | Everyone has it | Nobody has it |
| Frequency | Yearly | Hourly |
| Longevity | Novelty | Still used after months |
| Discoverability | Hidden | Found without help |
| Simplicity | Needs a manual | Obvious |
| Consistency | Clashes | Feels native to WinOrbit |
| Integration | Standalone | Makes other features better |
| Customisation | None or overwhelming | Just enough |
| Accessibility | Excludes users | Works with Reduced Motion, keyboard, screen reader |
| Performance | Raises idle cost | Zero when off, in budget when on |
| Reliability | Depends on undocumented behaviour | Documented APIs, tested |
| Privacy | Network by default | Local only or opt-in through the gate |
| Differentiation | Worse than competitors | Clearly better |
| Maintainability | Breaks with Windows updates | Stable APIs |

**Process questions (74.01–74.12).**

* Prototype first: for any visual feature, yes (74.01–74.02). Compare 2–3 concepts.
* Ordinary users: the owner + three friends, with a 1–5 rating and "would you keep it on" (74.03).
* Test on four backgrounds: dark detailed, bright, flat black, flat white (74.04).
* Re-evaluate after two weeks of daily use (74.05).
* Launch new big visuals as **Experimental** in Settings first (74.06); default-on only after that (74.07).
* Limit to profiles where it's only useful in one context (74.08); optional module if it serves a subgroup (prayer times, agents) (74.09).
* Replace an existing feature when the new one does the same job better (74.10); wait if it depends on unfinished work (74.11).
* **Reject permanently (74.12)** if it needs injection, admin or default network access; if it depends on undocumented APIs that have broken before; or if it scores 0 on privacy.

## 75. Challenging the owner's own decisions

Answered honestly, as the inventory asks. These are observations to think about, not criticism.

* **Liquid glass (75.01–75.03, 75.26).** It's partly fashion (Apple made it popular in 2025). The *lens* is what makes WinOrbit's version worth keeping regardless of fashion: refraction is a physical property that tells you the island is an object. But not everything needs glass: Settings, the launcher and Music Mode's controls read better on solid or frosted surfaces.
* **Constellation lyrics (75.04–75.06).** It's very likely chosen partly because it looks great in reels. That's a fine reason for a *preset*, not for the default. The test is whether you leave it on for an evening.
* **Music Mode in WinOrbit (75.07–75.08).** It improves WinOrbit if it reuses the island's media pipeline and costs nothing when closed; it changes the purpose if it starts needing its own settings app, accounts or downloads.
* **Five presets (75.09–75.11).** Quality decides the number. Two excellent presets at launch (Album Glow, Minimal Mono) are better than five unfinished ones.
* **More ≠ better (75.12–75.15, 75.19).** The current product shows signs of "more": 13 themes, 17 clocks, 6 overlapping profiles. Refining the five most-used features (island, media, Control Centre, shelf, launcher) would add more value than twenty new small features.
* **Copying competitors (75.16).** The test is whether you can say *why* the competitor has a feature and who uses it. Phone transfer by QR, for example, exists because phone users share photos; WinOrbit rejected it because it opens a network port.
* **Complexity (75.17–75.18, 75.29).** Removing half the *visible* settings would improve the experience; keep the rest behind Advanced.
* **Glows, animation length, typography (75.20–75.22).** Fewer glows: yes, more premium. Shorter animations: slightly (closing at 70 % of opening). Simpler typography: yes.
* **Dark preference (75.23).** Real risk: light mode gets less testing. Every UI check should capture both.
* **Wallpapers hiding weaknesses (75.24–75.25).** Yes, anime/cinematic wallpapers make anything look good. Test on plain white and plain black; if the island looks flat there, that's what the no-wallpaper fallback (§26 in [10](10-island-motion-and-glass.md#26-liquid-glass-refining-what-exists)) fixes.
* **Animation and notifications everywhere (75.27–75.28).** Not every interaction needs animation (instant close, instant mute); not every event deserves a card (theme changes, Num Lock).
* **Maximum refinement (75.30).** Remove from view: Rainmeter manager, tweaks, Eyes, half the clocks and themes, overlapping profiles. Keep everything working.
* **What others would say (75.31–75.34).** A product designer would reject: per-word kinetic effects on fast songs, desktop-wide reactive effects, more themes. An ordinary user would be confused by: Settings' size, the difference between glances, profiles vs desktop sets vs themes. A music fan would want: correct lyrics and offsets more than effects. A customiser would want: free widget placement, shareable sets, better clock typography.
* **Abandoning ideas (75.35).** The framework in §74 exists so that the evidence decides; you've already shown this by rejecting live radio and phone transfer.

## 76. The final WinOrbit experience

| Question | Answer |
|---|---|
| Most recognisable feature (76.01) | The island as a lens: refractive glass that splits into droplets |
| Most recognisable animation (76.02) | The droplet split/merge, and content condensing onto the glass |
| Visual effect / material (76.03–76.04) | The lens rim; Clear liquid glass |
| Colour scheme (76.05) | Neutral dark glass with the album or wallpaper colour bleeding into the rim |
| Typography (76.06) | Segoe UI Variable for the interface, Orbit letters for clocks |
| Flagship desktop setup (76.07) | Taskbar-free: dock + island + Orbit clock + lyrics strip on a dark wallpaper |
| Flagship Music Mode preset / lyric style (76.08–76.09) | Album Glow by default; Constellation (glass droplets) as the showcase |
| Flagship widget (76.10) | Orbit clock; lyrics strip close behind |
| Flagship productivity feature (76.11) | File shelf + launcher verbs |
| Flagship intelligent feature (76.12) | Meeting quiet mode (mic detection) and visible profile rules |
| Flagship customisation feature (76.13) | One-click desktop sets with previews |
| Flagship interaction (76.14) | Double-click the art → Music Mode morph |
| In every installation (76.15) | Island, media, Control Centre, launcher, shelf, Taskbar-free mode (off until chosen) |
| Optional (76.16) | Everything online, AI, agents, prayer times, Music Mode's heavy presets, characters |
| Excluded even if competitors have it (76.17) | Injection, phone transfer by QR, live radio, AI by default, in-island web browser, VPN IP lookups |
| Redesign first (76.18) | Onboarding and Settings Home |
| Merge (76.19) | Profiles; Lo-fi/Ambient into Music Mode presets; game bar + System glance sampling |
| Remove permanently (76.20) | Nothing; demote instead |
| Only in WinOrbit (76.21) | Lyrics through a lens; liquid lyrics condensing on glass; droplet activity bubbles |
| Two-second recognition (76.22) | Glass pill bending the wallpaper, splitting into a droplet |
| Immediate install (76.23) | A before/after: stock taskbar → Taskbar-free WinOrbit desktop |
| Still used after six months (76.24) | Media, volume/output, shelf, launcher, low cost |
| Better than paid apps (76.25–76.26) | Polish of the daily features, privacy, lightness, open source, no trial wall |
| Everything working together (76.27) | One material, one motion, one engine for colour from art and wallpaper; every panel grows out of the island and returns to it |
| What's missing from the inventory (76.28) | **Reliability and recovery** (crash safe mode, settings migration), **multi-language**, **multi-monitor/DPI correctness**, **the dock itself** (taskbar replacement isn't in the inventory at all), and **how features are announced** (in-app "what's new") |
| Concepts nobody has considered (76.29) | The island as a movable magnifying lens; a "day ring" on the rim showing how much of the day has passed; lyrics refracted through glass; an agent-only exception to Focus |
| Ultimate version (76.30) | A desktop where Windows' taskbar is gone, one glass object at the top tells you everything at a glance, music turns the screen into a living album cover, and nothing costs anything until you look at it |

Sources: this file builds on [09](09-product-and-competitors.md)–[13](13-modes-ai-devices-edge-cases.md), the earlier research ([01–08](README.md)) and the competitor and reel research described above.
