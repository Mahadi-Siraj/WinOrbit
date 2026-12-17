# Parts IV–V: brand-level design, motion, island interaction, Music Mode

Answers to topics 20–33. Labels and sources are explained in [README.md](README.md).

---

## 20. What makes software feel premium

**What separates premium from amateur (20.01–20.07) [B/C: Apple HIG, Fluent 2, general design practice].** Premium design is mostly **consistency and restraint**, not effects:

* **One spacing scale.** Multiples of 4 px. In WinOrbit: 4, 8, 12, 16, 24, 32.
* **One type scale** with three or four sizes per screen, at most.
* **Aligned edges and real hierarchy.** One primary thing per view.
* **Identical behaviour for identical controls.** Every toggle animates the same way.
* **Instant feedback.** Something reacts within 100 ms of a press.
* **Few colours.** One accent, neutrals, and status colours used only for status.

**Glass, gradients, shadows (20.08–20.10).**

* **Glass looks real when it:** refracts at the rim, keeps text readable (tint thick enough — `ReadableTintOpacity`), has a thin bright edge on one side, and has a soft shadow that matches the light.
* **Glass looks cheap when it:** blurs everything uniformly, sits at low contrast, or has an even outline all round.
* **Gradients** look deliberate when they use two close hues and run in one direction.
* **Shadows** should come from one light source, be soft, and be darker in light mode than in dark mode.

**Coherence and crowding (20.11–20.13).** An app feels coherent when every page is built from the same components (`PageKit`, `WidgetLook`). It feels crowded through **too many alignments**, not too many items — five different left edges look busy even with only six elements.

**Judging polish objectively (20.14–20.15, 20.20).** Checklist per screen:

* everything sits on the grid;
* at most two font weights;
* contrast ≥ 4.5:1 for text;
* every interactive element has hover, press and focus states;
* nothing moves without a reason.

AI can check the first three automatically from screenshots and XAML. It **cannot** judge taste reliably. Use people for that: a 5-second test ("what is this?", "what can you click?") with three friends who have never seen it.

**Liquid glass and effects (20.16–20.19) [Challenge].**

* Liquid glass is a 2025–26 trend (Apple's iOS 26). Trends date.
* Make the **structure** timeless (grid, type, motion principles) and the **material** swappable. WinOrbit's theme engine already separates them: glass is a material choice, and the Solid and Clear themes exist.
* WinOrbit would likely feel **more** premium with fewer simultaneous effects: glow + glass + gradient + shadow on one surface is too much.
* Rule: at most **two** depth cues per surface.

## 21. A complete WinOrbit design system

**Is there a central design system? (21.01) [Measured].** Partly.

* Tokens live in `Design/ThemeEngine.cs` (resources like `T.Text`, `G.Tint`), `Controls.xaml`, `WidgetLook.cs` and `PageKit.cs`.
* There is **no written token spec** and no enforcement, so new code can still hard-code colours and margins.

**What to define (21.02–21.13).**

* **Colour tokens:** Text / TextMuted / Accent / Surface / SurfaceRaised / Border / Success / Warning / Danger.
* **Spacing:** 4 · 8 · 12 · 16 · 24 · 32.
* **Corner radius:** 6 for controls, 12 for cards, the island's own radius, and pill.
* **Type:** Caption 11 · Body 13 · Subtitle 15 · Title 20 · Display 28+, in Segoe UI Variable. Numbers use tabular figures.
* **Elevation:** three levels of shadow.
* **Motion:** see §24.
* **States:** rest, hover, pressed, focused, disabled, selected, error. Each must be visibly different **without relying on colour alone**.

**Enforcing it (21.14–21.17).**

* Add a unit test that scans `.xaml` and `.cs` for hex colour literals and raw `Margin="13"`-style numbers outside the design files, with an allow-list. This is cheap, and it stops drift.
* Write the tokens into `docs/DESIGN-SYSTEM.md`. A machine-readable JSON is optional; the C# resource keys already *are* machine-readable.

**One system or competing systems? (21.18) [Challenge].**

* The built-in themes, including the 7 new palettes, are variations of **one** system: they all go through `ThemeEngine.Apply` and keep the same structure.
* User themes can break readability. The engine already forces a minimum tint and a text-contrast fallback.

**Protecting users' desktop sets (21.19).** Token renames must keep the old keys as aliases. Desktop sets store widget kinds and positions, not colours, so a design overhaul doesn't break them.

## 22. Colour, themes, dark mode

**Accent and saturation (22.01–22.04, 22.10).**

* Pick the accent from the wallpaper or palette, then **clamp** it:
  * saturation ≤ about 70 % in dark mode;
  * lightness tuned for contrast ≥ 3:1 against the surface for UI elements.
* `ColorMath.ForMode` does this. `ReadableOnLight` targets 4.5:1 for text.
* Warm or cool temperature sets the mood, but readability comes first.

**Dark and light designed separately (22.05–22.08) [B: Material/Apple/Fluent all recommend this].**

* **Dark mode:**
  * Use elevated dark greys, not pure black. Pure black makes glass edges vanish and causes smearing on OLED.
  * Shadows barely show, so express elevation with **lighter** surfaces.
  * Secondary text is about 60–70 % of primary contrast, but never below 4.5:1 for small text.

**Status and colour (22.11–22.12).** Green, amber and red always pair with an icon or word. WCAG 1.4.1 says colour must never be the only signal. The game bar's thresholds should also change the label weight or add a glyph, not just the colour.

**Album and wallpaper colours (22.13–22.16).**

* **Extraction:**
  * k-means or median-cut on a 64×64 thumbnail (already done in `Wallpaper/Palette.cs`);
  * reject near-grey and near-black clusters as accents;
  * clamp them with `ForMode`.
* **Changing art:** cross-fade over 300–500 ms, faster if the track was skipped quickly.
* **Text over wallpaper:** measure the actual blurred pixels under the text (already done for bare widgets), then pick light or dark ink plus a scrim if contrast is below 4.5.

**Validating user colours (22.17).** Parse the colour. Reject alpha below 0.2 for text. If contrast is too low, warn and use the fallback — this is what `TextColour(..., out own)` now does.

**Is colour psychology real? (22.18) [Challenge, C].** Popular claims ("blue = trust") are weakly supported and culture-dependent. Use colour for **meaning and contrast**, not psychology.

**Is 4.5:1 enough on translucent, moving backgrounds? (22.19) [Challenge, Inference].** WCAG's ratio assumes a solid background. On glass over a moving wallpaper, compute contrast against the **worst-case** pixel under the text, not the average. Aim for 7:1 for small text on glass, or add a tint or scrim.

**Automatic fixes and theme count (22.20–22.21).**

* An "Increase readability" switch that thickens tint across all themes is worth adding (high value, low cost).
* Thirteen-plus themes are fine **because** they share one engine. More themes are not more value; 3–4 great defaults plus palettes is enough.

## 23. Typography, icons, hierarchy

* **Typefaces (23.01–23.03).** Segoe UI Variable is free, installed on Windows 11, hinted for screens, and avoids any licence risk.
  * On Windows 10 it falls back to Segoe UI.
  * Custom display fonts are fine for clocks and widgets **only** if the licence is OFL or similar, and the font is bundled with its licence file.
  * Never bundle Apple's SF fonts: their licence forbids use outside Apple platforms.
* **Weights and numbers (23.04–23.05).**
  * Titles: Semibold. Labels: Regular. Big numbers: Light or Semilight.
  * Clocks and metrics must use **tabular figures** (`Typography.NumeralAlignment="Tabular"`) so digits don't jitter.
* **Spacing, alignment and long text (23.06–23.08).**
  * Track caps out slightly (+5–10 %); never track lowercase body text.
  * In small, changing layouts, align to the leading edge, never centre multi-line text.
  * Long titles: fade out the edge or use a slow marquee **only while expanded**, with the full name in a tooltip. Never shrink the font size to fit.
* **Languages and scaling (23.09–23.10).**
  * WPF supports right-to-left via `FlowDirection`, but every custom layout must be tested with Arabic. You read Arabic, so you are the ideal tester.
  * Text scales with DPI automatically in WPF. Test at 125–200 %.
* **Icons (23.11–23.13).**
  * Use one family: Segoe Fluent Icons plus `LineIcons.cs`, all with the same stroke and size.
  * Icon-only buttons need a tooltip **and** an automation name for screen readers.
* **English-only dates (23.14) [Challenge].** Forcing English day names keeps the look consistent but is worse for non-English users. Better: show dates in the system culture, with an "English everywhere" override. This is cheap, as `DateTimeFormatInfo` does it.
* **Seventeen clock styles (23.15).** They stay coherent only if they all draw from the same type tokens and numeral settings. Audit them as a set in one screenshot grid.

## 24. Motion design and animation engineering

**What feels natural and premium (24.01–24.02) [B: Apple WWDC23 "Animate with springs"; Fluent motion docs].**

* Motion should **continue from where the element was**. Springs keep velocity when interrupted.
* Motion should explain *where something came from and went*.
* Motion should be brief, and should settle without visible wobble.

Apple's model: describe a spring by **perceptual duration plus bounce**.

* Apple's examples are `duration 0.5, bounce 0` (smooth), `0.15` (snappy) and `0.3` (bouncy).
* Conversion: stiffness = (2π ÷ duration)², damping = 1 − 4π × bounce ÷ duration (mass 1). WinOrbit's `Springs.cs` uses damping ratios. Map its presets to this model so they can be talked about the same way.

**Durations (24.03–24.04, 24.08) [Challenge].** "100 / 200 / 300 ms" are rules of thumb, not universal; distance and size change what feels right. Fluent's own tokens are:

* 83 ms (control faster);
* 167 ms (control fast);
* 250–333 ms for larger moves;
* "fast out, slow in" easing.

Practical WinOrbit budget:

| Action | Duration |
|---|---|
| Hover feedback | ≤ 100 ms |
| Press | 80–120 ms |
| Small card in | 200–300 ms |
| Island expand | 350–500 ms (spring) |
| Collapse | about 70 % of expand |
| Exit | always faster than entry |

**Overshoot (24.05–24.07).**

* Use springs for anything the user can interrupt (island, cards); use easing curves for fades and colour.
* Overshoot of ≤ 2–3 % of the distance reads as premium. Above about 5 % it reads as cartoonish.
* The 19 Nov measurement already moved WinOrbit to "≤ 2 % past, settled within 0.6 s".

**Interruption (24.09–24.10).** Retarget the running spring from its current position and velocity. Never restart from the beginning or snap. Keep one source of truth for the island's target state; rapid hovers only change the target.

**Shape morphing and bubbles (24.11–24.12).**

* Morph by animating width, height and corner radius together on one spring, with content cross-faded at mid-flight.
* Side bubbles should separate with a short "neck" (metaball-style) and rejoin with the same motion reversed. This is already WinOrbit's droplet split.

**Hover, press and meaning (24.14–24.15).**

* Hover = a subtle highlight; press = scale to 0.97 or darken; release = spring back.
* Motion shows hierarchy: the more important element moves first, and secondary elements follow 30–50 ms later.

**Refresh rates and frame pacing (24.16–24.19) [B].**

* WPF renders at the display's refresh rate on the composition thread, and animations are time-based, so 60, 144 and 240 Hz all work.
* Each monitor in a mixed setup composes at its own rate.
* Measure **frame-time consistency** (missed or late frames, 99th-percentile frame time), not average FPS. WinOrbit's own capture tool (19 Nov) already measures "moving frames on time". PresentMon 2.x reports present-to-display timing per process.

**Reduced Motion and weak GPUs (24.20–24.21).**

* With Reduced Motion on, replace movement with fades or instant changes. Keep state changes visible, and never remove feedback.
* On weak iGPUs:
  * keep animated areas small;
  * avoid animating blur radius or shader parameters every frame;
  * let `RenderGuard` drop to static glass if frames are missed.

**Is the motion actually smooth? (24.22–24.23) [Challenge].** Measured on one 60 Hz desktop: 91–97 % of moving frames were on time, and the first frame was usually one refresh late. Unknown on 144 Hz, iGPUs and laptops. Fewer frames saves CPU (−41 % frames gave −35 % CPU per card) but only if the motion still looks continuous, so cut ringing, not frames.

**One animation engine (24.24).** Yes. `Springs.cs` plus `IslandFeel` should be the only place where durations and spring constants live. A unit test can forbid stray `Duration="0:0:0.3"` literals outside the motion files, like the colour test in §21.

## 25. Dynamic Island interaction design

**Size, position, edges (25.01–25.04).**

* Resting about 200×32–36 px at 100 % scaling (scale with DPI), top-centre by default.
* The island must never cover a maximised window's title bar buttons (min/max/close sit at the top-right, so top-centre is safe), and it should yield when a window is dragged under it.
* Left and right edges suit ultrawide screens. Bottom suits people with a top taskbar.
* All edges must keep the same interaction logic, rotated (AGENTS.md rule).

**What it shows, and priority (25.05–25.10).**

* **Permanent:** at most one glanceable item (clock *or* media *or* nothing — this is already a setting).
* **Temporary:** state changes.
* Priority order:
  1. call / microphone in use (privacy);
  2. timer finishing;
  3. charging and critical battery;
  4. a notification the user opted into;
  5. media;
  6. downloads;
  7. ambient items.
* When several happen at once (25.09):
  * the highest takes the main capsule;
  * the second becomes a side bubble;
  * the rest queue;
  * nothing is dropped silently.
* An urgent item interrupts for ≤ 3 s, then yields back.

**Dismissing, hover vs click, accidents (25.11–25.13).**

* Temporary cards dismiss themselves (2–6 s depending on importance), or on swipe, click or Esc.
* Hover = peek (after the hover delay, already a setting); click = commit and expand.
* Prevent accidental opening with the hover delay plus a "dwell" requirement (the pointer must rest), and ignore fast passes on the way to the top edge.

**Keyboard, touch, focus (25.14–25.16).**

* **Keyboard:** a global shortcut opens the island; Tab and arrows move; Esc closes; every action reachable.
* **Touch:** tap = click, swipe down = expand, swipe up = collapse. `Design/Touch.cs` exists — test it on a touch laptop.
* **Never steal focus:** the island must use `WS_EX_NOACTIVATE` except while a text field in it is used.

**Games, fullscreen, priorities (25.17–25.19).**

* Hide while a fullscreen game or video is in front (already done via `ForegroundWatcher`). Queue notifications.
* Show the queue on return (25.18).
* Let the user set priority per activity, as a simple list order (25.19).

**Is Apple's model right for a mouse? (25.20–25.21) [Challenge].** Only partly. A Windows-native island should:

* respond to hover intent;
* support right-click menus and the scroll wheel (volume, seek);
* support drag-and-drop (the shelf);
* support keyboard shortcuts.

**Drop and scroll on the island** are the most Windows-native ideas WinOrbit has — lean into them.

---

## 26. Music Mode: the concept

**[D] 26.01–26.04: a simple, minimal, music-focused view with flowing lyrics and chosen backgrounds.**

* **Already exists [Measured]:** `Island/MusicView.cs` (845 lines) is the music view built in December — full lyrics and music.
* **Recommended next step:**
  * Make Music Mode **an expansion of the island** (a large panel), plus an optional **full-screen scene** on a chosen monitor (press F11 or double-click).
  * Do **not** make it a desktop layer; that competes with Wallpaper Engine.
* **Backgrounds** (§31): the current wallpaper (blurred), a solid colour, the album art (blurred and extended), an imported static image, an imported video.
* **Presets:** see §32.

**Purpose and behaviour (26.05–26.15) [Inference, your decision].**

* **Purpose:** a beautiful "now playing" for when you're listening, not working.
* While you work it stays the normal island (26.07).
* Full-screen is screensaver-like and opened on purpose (26.09).
* **Never** replace the Windows lock screen (26.10). Replacing it would weaken security and needs injection.
* **Entry:** a button in the media panel, a hotkey, or optionally automatically after N minutes of idle while music plays (off by default). Exit with Esc or a mouse move.
* **Off switch:** Music Mode gets its own switch and is never loaded until first opened.
* **Other parts of WinOrbit:** widgets hide in full-screen mode; the media controls are the same service (`MediaService`), not a copy.

**Does it belong in WinOrbit? (26.16–26.18) [Challenge].**

* It belongs **only** if it reuses the island's media pipeline and costs nothing while closed. Otherwise it should be a separate app.
* It is partly promotional — it looks great in Reels. That's a legitimate reason, as long as it doesn't slow the core.
* People return to it if it is the nicest way to see lyrics on their PC and starts instantly.

## 27. Kinetic lyrics

**How to do it in WPF (27.01) [Inference, technical].**

* Render each word as a `TextBlock` or `GlyphRun` laid out once per line, and animate transforms and opacity. Never re-layout every frame.
* For more than ~60 animated words, draw on one `DrawingVisual` per line.

**Timing granularity (27.02).** Granularity depends on the data:

* **Line timing** is what LRCLIB usually provides ([LRCLIB API](https://lrclib.net/docs)).
* **Word timing** is rare (see §29).

So the default must animate **line by line**, with words revealed by estimated timing within the line. Call it "estimated", never "word-synced" (§29.20).

**Style rules (27.03–27.19).**

* **Emotion** can be read from audio energy (loudness) and tempo, not from meaning. Calm = slow fades; loud = scale pulses.
* **Directions:** pick one per preset and keep it. Random directions read as noise (27.18).
* **Size:** grow the sung word at most about 10 %, and keep the rest at full opacity. Readability first.
* **Previous and next lines:**
  * previous line: 40 % opacity, above;
  * next line: 60 %, below;
  * pauses longer than 3 s show a soft "♪" breathing dot;
  * instrumentals show the title and art.
* **Repeated lines:** reuse the same animation so the chorus is recognisable.
* **Long lines:** wrap at a word boundary into two balanced lines. Never shrink below the minimum size.
* **Rap:** turn off per-word motion when the words-per-second rate is above about 4, and show the whole line.
* **Duets:** only if the source marks the voices. Otherwise one voice.
* **Multilingual and RTL:** lay out per line with `FlowDirection` from the script. For Arabic, animate the **whole word**, never letters, because joining letters breaks.
* **Translation:** a second, smaller line, only if the user supplies it or it comes with the source.
* **Intensity slider:** Off / Subtle / Full.
* **Overlaps:** keep a safe area away from controls.
* **Reduced Motion:** a static highlighted line with no movement (27.20).

**Readability vs motion (27.21) [Challenge, C].** Heavily animated text is measurably harder to read, so use motion only on the *current* line.

**Originality (27.22).** Base WinOrbit's lyric look on its own glass and droplet language — text "condensing" out of glass — rather than Apple Music's blur-in or VoxelVerse's flying words.

## 28. Constellation-style lyric visualisers

* **How the reference videos work (28.01–28.04) [Inference, D-grade source].** Those are almost certainly edits made with After Effects or Rive.
  * A real-time version places each word as a node (Poisson-disc sampling to avoid overlaps).
  * It links each new word to the nearest one to three earlier nodes.
  * It fades out old nodes after N seconds.
* **Driving it (28.05–28.12).**
  * Timing comes from the lyrics; brightness pulses come from audio energy.
  * Use deterministic layout (seeded by the song title) so the same song looks the same every time.
  * The current word gets the accent colour and 1.2× scale.
  * Density follows words per second, capped at about 25 visible nodes.
  * Recompute layout on resize, in normalised 0–1 coordinates.
* **Cost and genre fit (28.13–28.15).**
  * One `DrawingVisual` and lines drawn with `StreamGeometry` is cheap. Avoid per-node elements and per-node effects.
  * It doesn't suit every genre — rap and metal at high word rates turn into clutter — so it is one preset, not the default.
* **Making it original (28.16).** Original node shapes (glass droplets), and connections drawn as liquid bridges, the same metaball language as the island.

## 29. Lyrics sources, accuracy, synchronisation

* **Where lyrics come from (29.01–29.03) [B/C].** WinOrbit uses **LRCLIB**:
  * free, no key, crowd-sourced;
  * line-synced LRC; word-level is rare;
  * opt-in, and listed in PRIVACY.md.
* **Licensed providers** (Musixmatch, LyricFind) license lyrics from publishers, with paid API plans, attribution badges and display limits. They are not compatible with a free, no-account, no-key app.
* **Licensing (29.04–29.06) [C, not legal advice].**
  * Lyrics are copyrighted texts. Displaying them publicly needs a publisher licence. LRCLIB's crowd-sourced data sits in a legal grey area, like most free lyric tools.
  * Lowest-risk stance:
    * fetch only on demand (not in bulk);
    * show while playing;
    * cache only for the current session, or a small local cache the user can clear;
    * never redistribute lyrics in the repo or in promo videos.
* **Your own LRC files (29.07).** Yes. Support a `.lrc` file next to the audio file, plus a user folder. This adds enhanced LRC `<mm:ss.xx>` word tags for free, and needs no network.
* **Missing or wrong lyrics (29.08–29.11).**
  * When none are found, show "No synced lyrics" plus the art. Never a fake animation.
  * Detect a wrong match by duration (reject if off by more than 3–5 s; LRCLIB matches on duration) and by title normalisation:
    * strip "(sped up)", "remastered", "live";
    * try the original title next;
    * for sped-up or slowed versions, scale the timestamps by the duration ratio and label the result "estimated".
* **Staying in sync (29.12–29.16).**
  * Re-anchor on every position update from the media session, on seek, and on play/pause.
  * Between updates, extrapolate with the playback rate.
  * Correct drift by snapping when the error is above about 150 ms, and easing when it is smaller.
  * Network delay affects only the first fetch, not the sync.
* **Service down (29.17).** Cache the last good result and show the source's status quietly.
* **Generating timing locally (29.18–29.19).** Forced alignment (whisper-style timestamps on the separated vocal stem) is possible offline, but heavy: model download, GPU time, about 80–90 % word accuracy on clean vocals and worse on rap or effects. Not suitable as a default.
* **Honesty about word sync (29.20–29.22) [Challenge].**
  * You **cannot** promise word-level sync when only line timing exists. Estimated word timing must be labelled.
  * The fallback that still looks premium: line-level highlighting with a smooth fill sweep across the line's duration. It is honest and it looks good.

## 30. Audio-reactive graphics

* **Capture (30.01–30.04) [B: Microsoft Learn].**
  * **WASAPI loopback** on the default render device gives the system mix. WinOrbit already reads Windows' peak meter for the music bars, which is cheaper.
  * **Process loopback** (`AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK`, include target process tree) isolates **one app's** audio, for example Spotify only.
    * The docs list **Windows 10 build 20348** as the minimum. That is Windows Server 2022, not 19041 (2004), so on Windows 10 21H2/22H2 (19044/19045) it may be unavailable. Treat it as Windows 11-only until tested.
  * **Bass, mid and treble:** FFT of 1024–2048 samples at 48 kHz, grouped into bands.
* **What can be detected (30.05–30.08).** Beat detection (spectral flux onset), tempo (autocorrelation over a few seconds) and energy all work without ML. Separating vocals from instruments needs ML source separation, which is too heavy, so don't promise it.
* **Robustness (30.09–30.13).**
  * Normalise with automatic gain over the last ~5 s so loud and quiet songs both move.
  * Fade to idle after 1 s of silence.
  * Bluetooth latency of 100–250 ms means visuals lead the sound: offer an offset slider, or read the device latency when Windows exposes it.
  * Re-open capture when the default device changes (`MMNotificationClient`).
* **Smoothing (30.14).** Fast attack and slow release (attack about 30 ms, release about 250 ms) on each band. This is the single biggest factor in looking natural.
* **Architecture and GPU (30.15–30.16).** Audio analysis runs on a background thread at about 43–86 updates/s and writes into a lock-free snapshot. The UI reads the latest value on its render tick. Compute on the CPU (the FFT is tiny) and render on the GPU.
* **Privacy (30.17–30.18).** Analyse in memory, keep no buffers, never write to disk, never touch the network. Document it in PRIVACY.md (already the pattern). A unit test can assert the analyser type has no file or network references.
* **Cost (30.19–30.21).** Stop capture when no music plays or Music Mode is closed. **Lower-rate analysis (about 30 Hz) with good smoothing is indistinguishable from 86 Hz** for visuals, and halves the CPU.

## 31. Music Mode backgrounds

**[D] 31.01–31.04.** Wallpaper (WinOrbit already captures and blurs it), solid colour, album art and imported image or video are all straightforward.

* **Images (31.05–31.12).**
  * Gradients are a preset option.
  * Fit = cover (crop centre) by default, with a "fit" option.
  * Low-resolution art: blur and extend (a 2–3× upscale is fine when blurred) and never show it sharp above 1.5×.
  * Transition: a 600 ms cross-fade.
  * Readability: an automatic scrim — darken until lyric contrast ≥ 7:1 (§22.19).
  * Blur, saturation and tint sliders are per preset.
* **Video (31.13–31.16).**
  * Support MP4 (H.264/HEVC) through Windows Media Foundation (`MediaElement`), which is GPU-decoded. Skip exotic formats.
  * Don't re-render Wallpaper Engine or Lively — use the existing snapshot of what's on screen.
  * Pause video when hidden.
  * Decode images at display size (`DecodePixelWidth`).
* **Robustness (31.17–31.19).**
  * A missing file falls back to blurred album art, with a quiet note.
  * One background per monitor is only needed if full-screen mode opens on several monitors. Start with one.
  * Background settings are stored per preset.
* **Every format? (31.20) [Challenge].** Supporting every format is disproportionate. Images (JPG/PNG/WebP) plus MP4 cover about 99 % of cases.

## 32. The five proposed presets

* **Are Midnight Flow, Constellation, Album Pulse, Aurora and Minimal Mono the right five? (32.01) [Challenge].** They were chosen for how they sound, not from evidence.
  * Keep **Minimal Mono** (readability, Reduced Motion, low power) and **Album Pulse** (uses data every song has).
  * Treat the other three as experiments, each needing one prototype that you and three friends rate against Minimal Mono.
* **Shared rules (32.02–32.14).**
  * **One rendering engine** with presets as parameter sets: layout, motion, background, colour source.
  * Every preset supports lyrics and every background type unless technically impossible.
  * Users can duplicate and tweak presets.
  * **No automatic genre detection**: there is no reliable genre metadata in Windows' media session.
  * Each preset declares a cost tier (Low / Medium / High). On battery, High drops to Medium.
  * Sharing presets later uses the same JSON as themes, with validation.
* **Five good presets or thirty-one mediocre styles? (32.15) [B/C].** Five excellent presets beat 31 mediocre ones: choice overload and test burden grow with each preset.
* **Admission test and signature look (32.16–32.17).** A preset ships only if:
  * it holds 60 fps on the GTX 1660 and on an Intel iGPU;
  * it costs < 5 % CPU;
  * it is readable at 2 m;
  * it works with Reduced Motion.

  The signature look should be **"liquid glass lyrics"**: words condensing on glass over the art.

## 33. Music Mode cost and feasibility

* **Budgets (33.01–33.04) [Inference: targets to adopt, not measurements].** While Music Mode is open on a 60 Hz 1080p screen:

  | Resource | Budget |
  |---|---|
  | CPU | ≤ 3 % of the machine (≤ 0.5 core) |
  | GPU (dGPU) | ≤ 10 % |
  | GPU (iGPU) | ≤ 25 % |
  | Extra RAM | ≤ 60 MB while open |
  | After closing | back to the idle baseline within 10 s |

* **Where it runs (33.05–33.08).**
  * Keep Music Mode in-process as a lazily created module, like the game bar. A separate process doubles the .NET runtime cost (~30–60 MB).
  * WPF can render it; its weak spots are many animated elements and per-frame effect changes, so use `DrawingVisual` and pre-rendered blurred backgrounds.
  * Direct2D or Direct3D through interop (as `LiveGlass` already does with D3D11) is the escape hatch for particle effects. Use it only if WPF measurably fails the budget.
* **Adapting to the machine (33.09–33.14).**
  * Detect an iGPU or software rendering (`RenderCapability.Tier`) and pick a lower tier.
  * Frame rate cap: 30 / 60 / display.
  * On battery: the Low tier by default.
  * During a fullscreen game: never run.
  * When another app is using the GPU heavily: drop a tier if frame times rise.
* **Releasing resources (33.15–33.17).**
  * On close: stop audio capture, release visuals, and clear the image caches to null. Verify with `--memory-report` before and after.
  * Leak test: play for 2 h with a playlist (lots of art changes), sampling private bytes every minute; the trend must be flat.
  * When disabled: never constructed at all.
* **Is zero overhead realistic? (33.18) [Challenge].** "Active visualisation with no measurable CPU/GPU cost" is **physically impossible**. Drawing 60 frames a second costs something. The honest promise is "costs nothing when closed, stays inside its budget when open".
* **Low-end hardware and growth (33.19–33.20).**
  * On low-end hardware: drop blur, particles and video backgrounds; keep the lyrics.
  * To grow it without destabilising the island, put Music Mode behind an interface (`IMusicScene`) that the island hosts. It never touches island state directly.
