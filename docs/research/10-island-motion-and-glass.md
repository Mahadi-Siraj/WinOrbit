# Parts III, IV and VI: the island, motion, and glass

Answers to topics 6–13 and 26–29 of the Feature, UI/UX & Design Research Inventory (15 December 2026). Labels are explained in [README.md](README.md). Earlier, more technical answers on motion are in [03 §24–25](03-design-and-music.md#24-motion-design-and-animation-engineering) and on glass in [04](04-engineering.md); this file builds on them and does not repeat them.

---

## 6. The collapsed island

**What it shows at rest (6.01–6.05) [Inference + C: competitor survey].**

* **Default: the time**, small and calm. Every competitor that tested well (Island, NotchX, WinIsland) shows the time; an empty pill reads as "broken" to new users, and Windows users expect a clock once the taskbar is hidden (Taskbar-free mode makes this essential).
* Users then **add one glance on each side** (6.08): left and right slots, each one of: weather, battery, next event, agent status, CPU, keyboard layout, network. Island (exuupery) does exactly this and balances uneven sides; copy the *principle* (two symmetrical slots), not its layout.
* **Quiet glance** (empty until something happens) stays as an option for minimalists, not the default (6.05, see [14 §68](14-feature-decisions-and-inventory.md#68-existing-features-keep-redesign-merge-or-remove)).

**Changing through the day and by profile (6.06–6.07).** Yes, but only through profiles the user can see (Study shows the focus timer, Night shows only the time). Never by hidden guessing.

**Size and width (6.09–6.10).** The capsule already fits its content. Rules: minimum width = the time + padding; grows by content, never by more than 40 % of the screen; width changes animate with the "fit" spring.

**Music (6.11–6.12).** While music plays, the collapsed island shows **art + equaliser** on one side and **the time** on the other; the title appears on hover. When paused, keep the art for 5 minutes, dimmed, then return to the resting glance.

**Sleep and presence (6.13–6.16).**

* After 10 minutes with no input, fade the island to 60 % opacity; on screen lock, nothing (Windows' lock screen is in front anyway).
* **Pointer approach (6.15):** a gentle 2–3 % swell when the pointer is within ~40 px. It tells you the island is alive and touchable (Island's ferrofluid "reach" is a stronger version of the same idea).
* **Hover reveal (6.16):** hover shows a *peek* (title, next event, battery minutes) without opening the panel; click opens. This separates looking from doing.

**Eyes and playful glances (6.17–6.18) [Challenge].** Keep Eyes as an optional character, not a default. Island sells 26 characters as its Pro feature, which shows there is demand, but characters age quickly and clash with a premium look. If more are added, make them *WinOrbit-native* (a glass droplet with a face that follows the pointer and sleeps) and keep them to two or three.

**Premium vs gimmick (6.19–6.20).** Premium: one line of information, perfect alignment, numbers that don't jump (tabular figures), motion only when something changes. Gimmick: constant movement, more than three pieces of information, decorative icons. The collapsed island should never be taller than the taskbar it replaces (~48 px at 100 % scale) and never wider than it needs to be.

## 7. Shapes, position and appearance

**Shapes (7.01–7.06).** Keep the five (Capsule, Rounded, Square, Notch, Drop). The capsule stays the default. **Don't add new static shapes**; instead let *activities* borrow a shape temporarily: a timer becomes a ring around its digits, music becomes wide, an urgent alert gets a thicker rim (not a new silhouette, which would read as a different app). Music Mode doesn't need its own island shape: it is a different surface.

**Rim, corners, height (7.07–7.09).** Rim thickness follows the material (thin for clear glass, slightly thicker for frosted) and is not a user slider. Corner radius is derived from height (capsule = height/2; Rounded = 40 %), not set separately: independent corner sliders create shapes that look broken. Height stays three standard sizes (Slim, Regular, Tall): free height breaks icon alignment.

**Floating vs attached, offset (7.10–7.11).** Default: **floating 8 px below the top edge** (reads as an object, gives the lens something to refract). Notch shape attaches to the edge (0 px). Offsets in effective pixels so they scale with DPI.

**Other edges (7.12–7.13).** Bottom: mirror the top (expands upward). Left/right: the collapsed island turns vertical (stacked glance: icon over value), the expanded panel opens sideways at normal reading orientation. Never rotate text. WinOrbit already supports all four edges; this is a layout refinement for side edges.

**Free positioning, snapping, avoidance (7.14–7.16).** Edges only, plus sliding along the edge (done). Free floating makes it a widget. Snap points: centre and thirds of each edge. **Avoiding app controls:** per-app hiding exists; add Island's smarter version: hide only when *that app's window reaches the pill* (e.g. a maximised browser's tabs), or reserve a notch strip so maximised windows start below it.

**Reserve space or overlay (7.17–7.18).** Overlay by default; "reserve a strip" as an option (Windows AppBar API, the same documented call family as the taskbar). With Taskbar-free mode, the island should visually belong to the dock (same material and radius family).

**Monitors and resolution (7.19–7.21).** One island, on the monitor you choose, with an option to **follow the pointer** to another monitor (planned). Multiple islands = clutter; allow a second only for the dock's own status area. Physical size stays the same in effective pixels across DPI.

**The refined default (7.22) [Inference; verify with the owner].** Capsule, Regular height (≈34 ep), 8 ep top offset, horizontal padding = height × 0.5, icon 16 ep, text 13 ep Segoe UI Variable Semibold for the time, Clear glass with a thin neutral rim, no glow.

## 8. The expanded island

**What opens (8.01–8.04, 8.08).** Clicking opens **the activity you were looking at** if one is showing (music → music panel, timer → timer), otherwise **Home**: a smart overview with the player, two quick toggles and what's next. Different activities have different layouts, and media gets the most room.

**Tabs (8.05–8.07, 8.09–8.13).**

* Tabs: icons with a label on hover; the selected tab shows its label (saves width, stays understandable).
* Remember the last tab for 10 minutes, then return to Home.
* **Automatic switching** only when the panel is closed. Never switch tabs under the user's pointer (8.11): show a badge on the tab instead.
* **Pin open (8.12):** yes, a pin button; pinned panels never auto-close.
* **Scrolling (8.13):** inside lists (clipboard, notifications), never the whole panel.
* **Resize (8.05):** no free resizing; the "open size" setting (2.1) is enough.

**Compact/detailed and detaching (8.14–8.15).** One size per tab plus a "more" button that opens a proper window (e.g. music → Music Mode, calendar → agenda). Detaching panels into floating windows: only for Music (mini player) and the timer; for everything else it creates window management nobody wants.

**Layout system and transitions (8.16–8.18).** Every panel uses the 160 ep widget grid unit and 16 ep padding ([DESIGN-SYSTEM](../DESIGN-SYSTEM.md)). Tab changes resize with the "fit" spring while content cross-fades. Panels open toward available space automatically (already true on bottom/side edges).

**How much is too much (8.19–8.20) [C: Apple HIG].** Apple's expanded view is a larger version of the compact one with a single focus. Rule for WinOrbit: one primary object, at most six controls, at most three lines of secondary text per panel. Effortless = opens under 400 ms, first frame on time, no layout jump, and the content was already prepared while the pointer approached.

## 9. Context awareness

**Answer in one line (9.01–9.17) [Inference].** Yes, through **visible, editable rules**, all local, with a single "pause automation for 1 hour" override.

| Situation | Behaviour | Default |
|---|---|---|
| Media playing (9.03) | Music glance | On |
| Focus session (9.04) | Timer replaces glance, non-urgent cards held | On |
| Game or fullscreen (9.05) | Hide; summon by hotkey | On |
| Download/file copy (9.06) | Progress rim, only for > 10 s jobs | On where data exists |
| Laptop unplugged (9.07) | Battery minutes in the glance | On |
| Event in < 10 min (9.08–9.09) | Countdown glance, join link if in the `.ics` | On |
| Presenting / screen sharing (9.10) | Quiet: no cards except urgent; notification text hidden | On |
| Headphones connected (57.07) | Card with battery; optional profile switch | Card on, switch off |

* **Communicate changes (9.14, 57.17):** a one-line card "Switched to Study (VS Code opened) · Undo".
* **Never automatically (9.17):** change theme or wallpaper while you work, move the island, open a panel, play sound, or switch profiles during a call or a fullscreen app.
* **Local only (9.16):** all signals are local (foreground window class, media session, power state, calendar file). No cloud, no AI.

## 10. A complete motion system

Most numbers were set in [03 §24](03-design-and-music.md#24-motion-design-and-animation-engineering) and live in `IslandFeel` ([DESIGN-SYSTEM › Motion](../DESIGN-SYSTEM.md#motion)). Answers to the new questions:

**Signature style (10.01–10.04).** **"Liquid but precise"**: springs with almost no overshoot, content that blurs out and *condenses* back in, and a droplet that splits and merges. Soft rather than elastic or energetic. All features share the same springs; only the *amount* of travel differs.

**Durations (10.05–10.07) [B: Microsoft Learn timing tokens 83/167/250 ms; Apple WWDC23 springs].**

| Interaction | Duration |
|---|---|
| Hover, press | 80–120 ms |
| Switch, small icon change | 167 ms |
| Card in / tab change | 250–300 ms |
| Island expand (spring) | 350–500 ms perceived |
| Close | ~70 % of opening |

**Springs vs easing, overshoot (10.08–10.13).** Springs for anything that moves or can be interrupted (island, cards, sliders, switches); easing for opacity, colour and blur. Overshoot ≤ 2–3 % of distance; more than about 5 % reads childish. No anticipation wind-up (it delays the response the user asked for). Settling: yes, but invisible (≤ 1 visible oscillation).

**Sequence, interruption, velocity (10.14–10.17).** Container first, content 30–60 ms after; secondary items stagger by 30 ms, at most three steps. Interrupted motion retargets from the current position and velocity (`Springs.To` already does this); repeated clicks reverse immediately; direction changes keep velocity.

**User choice (10.18–10.23).** Keep the two feels (Calm, Lively) plus Reduced Motion and the speed scale (0.75–1.35×). Don't add a third feel until someone asks. A "restrained professional" preset is Calm at 0.85× with content fades instead of blur; "fluid premium" is today's Calm; "playful" is Lively. Profiles may pick a feel (Night → Calm, Gaming → minimal).

**Identity and audit (10.24–10.28).** Never customisable: the droplet split/merge, content condensing, and the expand spring's shape (only its speed). To find animations that add no value (10.25–10.26), run the existing capture tool on each activity and remove any motion that doesn't explain where something came from or went. Recognisable across themes (10.27): yes, because identity lives in the motion shapes, not colours. Better than competitors (10.28): on-time frames (we measure them; nobody else publishes this), interruption without jumps, and Reduced Motion that still shows every state change.

## 11. Island morphing

* **Stretch order (11.01–11.03).** Width and height animate together on one spring, with width leading by ~40 ms when opening horizontally (it reads as "opening" rather than "growing"). Expand from the edge it's attached to, not the centre. Content enters from the direction it's related to (a notification from its side bubble).
* **Liquid edges (11.04).** A small droplet bulge at the start of growth (already: droplet swell). No continuous wobble.
* **Click compress (11.05).** Yes: 0.97 scale press, spring back.
* **Swell on new activity (11.06–11.07).** Yes, a 3–4 % swell; new content emerges from inside the capsule (never slides in from off-screen).
* **Content timing (11.08–11.10).** Content fades in after the container is ~60 % open; art and icons **move continuously** between collapsed and expanded positions (shared element transition). The art tween is the single most "Apple-premium" detail and is worth building.
* **Shape-to-shape, splitting, merging, bridges (11.11–11.14).** Splitting into side bubbles and merging back with a metaball neck already exists; that is the identity, keep it. Liquid bridges between related bubbles only during the split/merge, not permanently.
* **Breathing (11.15–11.16).** No continuous breathing: it attracts the eye forever and costs a frame every refresh. Allowed only while an agent is "working" or a timer runs, and then very slow (≥ 4 s cycle, ≤ 2 % scale).
* **Dragging (11.17–11.19).** Momentum when dragged along the edge, a soft spring into the snap point, small deformation in the drag direction (≤ 3 %).
* **Premium vs decorative (11.20).** Premium = transformations that explain a change (open, split, merge). Decorative = transformations that happen on their own.

## 12. Micro-interactions

* **Hover / press (12.01–12.02):** hover lightens the surface by one elevation step within 100 ms; press scales to 0.97 and darkens slightly; release springs back. Same for every control.
* **Switches, icons, sliders (12.03–12.08):** switches move physically (already: touch physics in 2.1); icons morph between states (outline → filled, mute slash draws on); sliders follow the pointer exactly (no lag) and animate only when changed from outside.
* **Volume icon reacting to level (12.09):** yes, cheap: the speaker waves reflect the peak meter WinOrbit already reads.
* **Bluetooth/Wi-Fi/charging/battery animations (12.10–12.13):** one short animation per state change (see §13), not continuous. Charging fill: yes, a single fill sweep when plugged in; adapting to charging speed is not possible reliably (Windows reports rate only on some laptops).
* **Copy confirmation, download done (12.14–12.15):** a tiny check that draws on in the island (≤ 600 ms). Off for the clipboard by default if clipboard history is off.
* **File drag toward the island (12.16–12.17):** yes: within ~120 px the island swells and shows "Drop to shelf"; over it, the rim brightens. This is the shelf's main discoverability.
* **Widget snap, theme change, profile switch (12.18–12.20):** snap gives a 1-frame outline + spring settle; theme changes cross-fade the whole UI over 300 ms; profile switches change everything in one coordinated 400 ms transition.
* **Sounds (12.21–12.22):** optional, off by default, three sounds at most (open, done, attention), very quiet. Sounds in a desktop app get annoying within a day for most people.
* **Clarity and instant feedback (12.23–12.24):** keep micro-interactions that confirm an action happened (press, switch, copy, drop). Actions that must feel instant with **no** delay: closing anything, mute, play/pause, stopping a timer.

## 13. Activity-specific animations

**One system, eight motion signatures (13.13–13.20) [Inference].** Give each *category* one motion + one colour, so you recognise it before reading:

| Category | Motion | Colour |
|---|---|---|
| Media (new song 13.01) | Art cross-dissolves, equaliser restarts | Album colour |
| Power (charging, low battery 13.02–13.03) | Charging: one fill sweep left → right. Low: a slow double dip of the rim, again at 10 % and 5 % | Green / amber → red |
| Connection (Bluetooth, USB, Wi-Fi 13.04–13.06) | Icon draws on, then device name slides in | Blue |
| Capture (screenshot 13.07) | Thumbnail drops in from the top with a flash of the rim (not a screen flash) | Neutral |
| Done (download, build, task 13.08) | Check draws on, swell | Green |
| Time (calendar reminder, focus end 13.10–13.11) | Ring completes | Accent |
| Call (13.09) | Two slow pulses, stays until answered or dismissed | Green |
| Agents (13.12) | "Working" = slow shimmer along the rim; "waiting for you" = attention pulse; "done" = check | Purple |

* **Unique entrances per activity (13.15–13.16):** no; unique per *category*. Per-activity animations would break consistency and multiply test work.
* **Importance and repetition (13.18–13.19):** more important = stays longer, not moves more. Repeated events (Caps Lock ×5) use a simplified fade after the first.
* **Sync with widgets (13.17):** yes when cheap (the battery widget fills at the same time as the card).
* **Never** flash more than three times a second, and Reduced Motion replaces every signature with a fade (WCAG 2.3.1, 2.3.3 [B]).

## 26. Liquid glass: refining what exists

**Does it look premium today? (26.01–26.04) [Measured 3 Dec 2026, owner's setup; Inference].** Yes in most screenshots, especially on detailed wallpapers. It looks weakest over flat or very dark wallpapers, where there's nothing to refract, and over bright white, where the rim disappears.

**What makes glass look cheap (26.02) [C].** Blur without refraction; a uniform white border; no edge highlight; too much transparency so text fights the background; saturated rainbow edges; glass on top of glass.

**Recommendations (26.03–26.30).**

* **Refraction strength:** adaptive. Stronger at the rim (the lens), near zero in the middle where text sits. Today's strength is right for the island; reduce it on large panels.
* **Rim:** thin (1–1.5 ep) and **brighter on the side facing a simulated light** (top-left by default). A fixed light source is cheap and makes the glass read as a physical object (26.09). Cursor-following highlights only on hover, and only on the island.
* **Chromatic dispersion:** extremely subtle (≤ 1 px), only at the outer rim (26.11–26.12). Strong rainbow fringes read as a cheap effect.
* **Dynamic flexing:** the lens may flex slightly during expansion (26.13–26.15, already does), no wobble after transitions (26.16).
* **Light sweep:** one sweep across the rim on opening, none on closing (26.17–26.18). Off under Reduced Motion.
* **Adaptive opacity:** glass becomes more opaque automatically when text contrast would drop below 4.5:1 over the current backdrop (26.20–26.21) [B: WCAG 1.4.3]. This matters more than any new effect.
* **Clear vs frosted:** different behaviour (clear refracts and stays thin; frosted blurs and uses a thicker rim). Don't mix them in one surface.
* **Shared material:** island, widgets and the dock use the same glass; Music Mode uses a softer, more opaque version because it sits over moving pictures (26.24–26.25).
* **No wallpaper visible (26.29):** fall back to a subtle gradient "studio backdrop" inside the glass so it never looks like flat grey.
* **Original properties (26.27–26.28):** WinOrbit's glass is a **lens**: it magnifies slightly at the rim, and its edge reacts to music (the album colour bleeds into the rim). Apple's Liquid Glass doesn't respond to audio.
* **Refine or redesign? (26.30):** refine. The system is sound; the gains are adaptive opacity, the light-facing rim and the no-wallpaper fallback.

## 27. Other materials

* **Keep non-glass surfaces (27.01).** Yes: they're the low-cost path and what many minimalists want.
* **What each should look like (27.02–27.05):** Solid = one elevation colour per theme with a 1 ep inner highlight; Smoked = 70 % dark tint with light blur; Gradient = two colours from the theme, 135°, very low contrast; Black = #000 only for OLED users, with a 1 ep #2A2A2A rim so the shape is still visible.
* **New materials (27.06–27.12):** add at most **one** new material, chosen by prototype. Best candidate: **Matte** (frosted without refraction, very readable). Brushed metal, ceramic, holographic, iridescent and liquid metal are novelty materials that dilute the glass identity; consider them only inside Music Mode presets.
* **Animation response per material (27.13):** yes, small differences only (glass flexes, solid doesn't).
* **Combinations and user materials (27.14–27.18):** any material with any theme; the Liquid Glass Editor already exposes blur, tint, refraction and highlight; keep it as the "advanced" path behind presets.
* **Too many choices (27.19):** yes, past five or six materials the product loses a recognisable look.
* **Default material (27.20):** Clear liquid glass with the lens.

## 28. Glows, shadows, borders, depth

* **Glow (28.01–28.08):** no permanent glow. Glow only during an activity, in that category's colour, and at low intensity. Album-coloured glow while music plays: yes, subtle, optionally pulsing with the bass at ≤ 10 % brightness change.
* **Rims (28.09–28.10):** keep Prism, Aurora and Accent rims but default to the neutral rim. No custom animated rims (they become rainbow edges quickly).
* **Shadows (28.11–28.14):** yes, one soft shadow that grows as the island expands (taller elevation); widgets use a lighter shadow than the island; settings use flat elevation colours, no shadows.
* **Interactive hints (28.15–28.17):** interactive elements get a 1 ep top highlight; inactive ones are flatter. Layered depth: at most three layers visible at once.
* **When it becomes cheap (28.18–28.19) [C].** Glow + saturated rim + gradient + particles together = "gaming RGB software". Pick at most two of glow, colour rim, gradient, motion at any one time.
* **Rich but mature (28.20):** richness from material and motion, restraint in colour.

## 29. Wallpaper-aware behaviour

* **Extract colours (29.01–29.03).** Yes, already done for the glass. Apply wallpaper colours to *accents* (selected tab, sliders, rim tint), not to every surface; text stays neutral.
* **Identity (29.04).** Themes keep their own neutrals; the wallpaper only tints.
* **When to change (29.05, 29.11–29.12).** Only after a meaningful wallpaper change (a new image, or a live wallpaper's average colour moving by more than a threshold for more than 10 s), with a 600 ms cross-fade. Continuous change is distracting.
* **Contrast adaptation (29.07–29.10).** Bare widgets switch text between light and dark per widget, using the luminance of the wallpaper under that widget, with a soft shadow when contrast is marginal. The island darkens over bright backgrounds (adaptive opacity, §26).
* **Control (29.13–29.14).** "Lock palette" and a "wallpaper influence" slider (Off / Subtle / Strong).
* **Monitors (29.15).** Each monitor's island/widgets follow their own wallpaper.
* **Desktop sets and Music Mode (29.16–29.18).** Sets regenerate accents from the new wallpaper; album colours override while the music panel or Music Mode is open, then cross-fade back.
* **Ugly combinations (29.19).** Clamp saturation and lightness of extracted accents into a safe band (for example, OKLCH chroma ≤ 0.15, lightness 0.55–0.75 in dark mode), and fall back to the theme accent if no colour passes contrast.
* **A signature feature? (29.20).** Yes, together with the lens: "WinOrbit always matches your wallpaper" is easy to show in a video.

Sources: [Apple HIG: Live Activities](https://developer.apple.com/design/human-interface-guidelines/live-activities); [Microsoft Learn: Timing and easing](https://learn.microsoft.com/en-us/windows/apps/design/motion/timing-and-easing); [Fluent 2 motion](https://fluent2.microsoft.design/motion); [WWDC23: Animate with springs](https://developer.apple.com/videos/play/wwdc2023/10158/); [WCAG 2.2: Three flashes](https://www.w3.org/WAI/WCAG22/Understanding/three-flashes-or-below-threshold.html); [Island (exuupery) README](https://github.com/exuupery/island).
