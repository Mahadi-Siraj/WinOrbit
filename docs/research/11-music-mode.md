# Part V: Music Mode, the complete experience

Answers to topics 14–25 of the Feature, UI/UX & Design Research Inventory (15 December 2026). Labels are explained in [README.md](README.md). The technical foundations were set in [03 §26–33](03-design-and-music.md#26-music-mode-the-concept): lyric sources and honesty about word timing (§29), audio capture and smoothing (§30), backgrounds (§31), the preset admission test (§32) and the cost budget (§33). This file answers the new, more detailed questions and turns them into one design.

---

## The design in one paragraph

**Music Mode is a room you enter from the island.** Double-click the album art (or press a hotkey) and the island's art and title fly out and grow into a full-screen or windowed scene: one big composition of **artwork, time and lyrics** over a background built from the album. Controls appear on mouse movement and hide after 3 seconds. Lyrics default to a calm, readable line view; the signature style is **constellation lyrics drawn in WinOrbit's own glass-droplet language**, and **liquid colour** is a background layer that responds to the music, not a fight with the words. It costs nothing until opened and stays within its budget while open ([03 §33](03-design-and-music.md#33-music-mode-cost-and-feasibility)).

## 14. What Music Mode should be

| Question | Answer |
|---|---|
| Biggest new feature? (14.01) | The biggest *visual* feature, second to Taskbar-free mode in priority. Taskbar-free mode is used every minute; Music Mode is used for an hour in the evening and in every promo video. |
| Immersive experience or expanded panel? (14.02) | Both, as two sizes of the same scene: the expanded music panel (exists, 2.1) and Music Mode (window or full screen). |
| Fullscreen, floating window, desktop background? (14.03, 14.07) | Full screen and window: yes. Desktop-background variant: later, only as a desktop-set option, because it runs while you work and competes with wallpaper apps. |
| Premium player, animated wallpaper or reel-style setup? (14.04–14.06) | A premium player *that looks like* the reels: the reels' appeal is dark room + big clock + compact art + lyrics, and all of that is achievable live. |
| Time, date, weather? (14.08–14.09) | Time and date yes (they're in every reference). Weather as an optional small line. Nothing else. |
| Distraction-free view? (14.10, 25.19) | Yes: "Clean" hides everything except the composition (also used for screenshots). |
| Island during Music Mode? (14.11–14.12, 24.15) | On the Music Mode monitor the island *becomes* the scene (it morphs in); on other monitors it stays and keeps showing the art. |
| Control through the visualisation? (14.13) | Click a lyric to jump (exists in the music view); scroll over the art to change volume; nothing hidden behind gestures that can't be discovered. |
| Auto-hide controls (14.14) | Yes, after 3 s without movement; Reduced Motion: fade, no slide. |
| Mouse-free (14.15–14.16) | Yes: Space play/pause, ←/→ seek 10 s, ↑/↓ volume, L lyrics style, B background, Esc exit. A global hotkey opens it (Ctrl+Alt+M is free in WinOrbit; Island uses it for mic mute, so make it rebindable). |
| Double-click artwork opens it (14.17) | Yes. |
| Auto-launch when music starts / close when it stops (14.18–14.19) | No auto-launch (surprising and intrusive); optional "after N minutes idle while music plays", off by default. When music stops: stay open, showing the paused state, close after 10 min. |
| Attractive while paused (14.20) | Yes: the background slows to near-still, lyrics dim, a large pause glyph in the composition. |
| Ambient without lyrics (14.21) | Yes, the instrumental layout (§20). |
| Saved configurations, separate settings, own identity, separate component (14.22–14.25) | Presets are the saved configurations; its settings live in one Music Mode page; visually it uses the softer glass; technically it's a lazily loaded module in the same app (a separate process costs 30–60 MB more, [03 §33](03-design-and-music.md#33-music-mode-cost-and-feasibility)). |
| Worth using daily (14.26) | It must be the *best place to read lyrics on a PC* and open in under half a second. Novelty fades; usefulness and speed don't. |
| Better than visualiser apps (14.27) | Integration: it already knows the track, art, lyrics and device, and it is one keypress from the island. Specialised apps need setup and run separately. |
| The first ten seconds (14.28) | 0–0.6 s: art flies from the island to centre-left while the screen darkens. 0.6–2 s: background blooms from the art's colours. 2–4 s: time and title type in; the current lyric line condenses on the glass. Then nothing moves except the music. |
| Genuinely immersive (14.29) | Large scale, darkness, no chrome, motion locked to the music, and silence when the music is quiet. |
| Unrestricted best version (14.30) | Live word-synced lyrics, an album-derived liquid background that reacts to bass, art that casts real colour onto the glass, and a multi-monitor composition, at under 3 % CPU. Everything except reliable word timing is buildable today. |

## 15. Layout

* **Primary element (15.01–15.04).** Three layouts, chosen per preset: **Artwork** (art large, lyrics small), **Lyrics** (lyrics large, art compact; the default because it's what the reels show), **Visual** (visualiser/background, no lyrics).
* **Artwork position (15.05–15.06).** Default: compact art card on the left third, lyrics to the right. Lyrics surround the art only in the Orbit style (§17).
* **Title, artist, progress (15.07–15.10).** Title and artist always visible, small. The progress bar is a thin line *in* the composition (under the title), in the album colour, never a chunky slider.
* **Controls (15.11–15.13).** Appear only when needed, in a small frosted (not clear) glass bar: clear glass over moving backgrounds is unreadable.
* **Clock (15.14–15.17).** The clock can sit top-left, centre or bottom-right and use any WinOrbit clock lettering. A "Clock & music" composition (huge time, one lyric line, tiny art) is the lock-screen look. Cinematic presets use smaller text and more empty space.
* **Screens (15.18–15.20).** Layout is computed from the aspect ratio: landscape = side-by-side; portrait = stacked; ultrawide (≥ 21:9) = art left, lyrics centre, clock right. Dual-monitor continuous compositions: no (bezels break them and the cost doubles); one Music Mode screen, island on the other.
* **Hiding and grids (15.21, 15.24).** Every element can be hidden. No free layout grid: three layouts × position options is enough.
* **Adaptive (15.22–15.23).** Long lines wrap into two balanced lines; during instrumentals the art grows and lyrics fade (§20).
* **How much customisation (15.25).** Presets on the surface; per element: show/hide, size (S/M/L) and position (3 options). Anything more goes behind "Customise preset".
* **The default (15.26).** Dark album-colour background (blurred art, deep), compact art card left, two lyric lines right with the current line bright, time top-left, title under the art, thin progress line.

## 16. Constellation lyrics: the core concept

**Why it appeals (16.01–16.02) [Inference from the owner's inspiration collection].** It turns words into a *picture of the song*: each line leaves a visible trace, so the screen tells the song's story as it goes. Scrolling lyrics show only "now"; constellations show "so far".

**How it should work.**

| Question | Answer |
|---|---|
| Each word a node, or phrases? (16.03–16.04) | Each **phrase** (2–4 words) is a node; single words only for slow songs. Per-word nodes become unreadable dust above ~2 words per second. |
| Lines: straight, curved, particles? (16.05–16.07) | Thin straight lines (0.75 ep) drawn from the previous node to the new one; **abstract**, not literal star maps. |
| Current phrase (16.08–16.09, 16.18) | Brightest, 1.1–1.2× scale, its incoming connection brightens as it's sung. |
| Past and future (16.10–16.12) | Past phrases stay as dim nodes (35 % opacity); upcoming phrases are **not** shown (they spoil the reveal and add clutter). A full line reveals over its duration. |
| Motion (16.13–16.17) | The whole structure drifts slowly (≤ 2 ep/s) and rotates ≤ 1° per 10 s; it breathes with loudness (≤ 3 % scale). No per-node jitter. |
| Ending phrases (16.19–16.20) | When a verse ends, its constellation fades and drifts away over 1.5 s; the next one starts in a new region. No particle explosions. |
| Same song, same shape? (16.21–16.22) | Yes: layout is seeded from the track (title + artist + duration), so a chorus looks the same every time and the song has a recognisable "shape". |
| Around the art, a centrepiece or the whole screen? (16.23–16.25) | Default: lyrics area only (right two-thirds). Whole-screen is the "Celestial" preset. |
| Sentence structure (16.26) | Line breaks from the lyric file define clusters; no grammar parsing. |
| Density (16.27–16.28) | Cap at ~25 visible nodes; faster songs shorten how long old nodes live instead of adding more. |
| Readability (16.29) | Text never smaller than 18 ep at 1080p, contrast ≥ 7:1 against the scrim, no node overlapping another (Poisson-disc placement), current phrase always horizontal. |
| Making it WinOrbit's own (16.30) | Nodes are **glass droplets** and connections are **liquid bridges** (the same metaball shape as the island's side bubbles). The current phrase *condenses* onto the glass (blur → sharp), the island's content animation. Nobody else can claim that link to an island. |

## 17. Constellation variations

* **Presets worth prototyping (17.01–17.05):** Minimal (words + thin lines, the default constellation), Celestial (adds a faint star field and atmosphere), Liquid (droplet nodes, bridges). Neon and 3D: no for now; neon is overused in competitor reels and 3D hurts readability.
* **Orbital lyrics (17.06–17.07):** yes as the **Orbit** style: phrases travel on two or three slow elliptical paths around the album art, current phrase at the front. Fits the WinOrbit name; one prototype.
* **Growing networks, verse structures, choruses (17.08–17.12):** the network grows through a verse and clears between verses; a chorus reuses its seeded shape and is 15 % brighter. Shape reflects intensity only through spacing (louder = slightly wider).
* **Art-driven geometry (17.13–17.14):** colour from the art, yes; geometry from the art (e.g. edge detection): no, too random.
* **Audio response (17.15–17.17):** connections brighten with bass ≤ 20 %; small light points travel along the *current* connection only; nodes give one soft ripple when activated.
* **Inactive nodes as background, user geometry, transitions between styles (17.18–17.21):** inactive nodes as faint background, yes. No geometry editor. No style changes mid-song.
* **Variety vs complexity (17.22):** three constellation variants (Minimal, Liquid, Orbit) are the right number.

## 18. Flowing lyrics and kinetic typography

* **Directions (18.01–18.07).** One direction per preset, never random: **Rise** (words float up from below like bubbles, then settle), **Drift** (slow left-to-right), **Wave** (words follow a gentle sine baseline). Words don't fly in from all sides or toward the viewer: it reads as noise ([03 §27](03-design-and-music.md#27-kinetic-lyrics)).
* **Voice-driven typography (18.08–18.11, 18.21).** Possible only from **loudness**, not from the voice itself (separating vocals needs ML source separation, too heavy). So: louder section → slightly heavier weight (variable font: Segoe UI Variable has a weight axis) and ≤ 10 % larger; quiet section → lighter and smaller. Sustained notes stretch letter spacing slightly while the line's time runs on.
* **Rhythm (18.12).** Word reveal follows the line's timing; with word-timed (enhanced LRC) files, exact; otherwise evenly spread and labelled "estimated".
* **Per-word animation, reactions, collisions (18.13–18.16).** Each word has one shared entrance (condense) and exit (fade up); neighbours ease aside by a few pixels when a word scales up. No collisions or bouncing.
* **Springs, sharpness, blur, dissolve (18.17–18.20).** Springs for position; the current word goes blur → sharp; upcoming words aren't shown; finished words fade over 400 ms.
* **Emphasis typography, echoes, trails (18.22–18.24).** No alternate fonts for emphasis; repeated words (e.g. "oh, oh, oh") show as a soft echo behind the first: yes, it's a nice detail; motion trails: no (cheap-looking and costly).
* **Mood (18.25).** Automatic only from loudness and tempo, never from "genre".
* **Restrained and energetic styles (18.26–18.28).** One "Intensity" slider (Off / Subtle / Full) on the same engine. Fast songs above ~4 words per second switch to whole-line reveal automatically.
* **Always readable (18.29).** Only the current line moves; everything else is still.
* **Choreographed, not random (18.30).** Consistent direction, consistent timing offsets, the same response to the same musical event, and seeded layout. Randomness is what makes generated lyric effects look cheap.

## 19. Liquid lyrics and colour pushing

**Verdict (19.25–19.30) [Inference; needs prototypes].** The owner's idea is good *if the liquid is a background layer and the words stay on a calm foreground*. Make liquid colour WinOrbit's signature **background**, and keep the words in the constellation/line styles.

* **Words pushing colour (19.01–19.05).** Yes, gently: when a phrase appears, it sends one soft push (a radial displacement of the colour field, ≤ 5 % of screen width) outward from its position. No per-letter displacement (unreadable, expensive).
* **Floating, emerging, dissolving (19.06–19.09).** Words float *above* the liquid (a soft shadow separates them); they emerge by condensing (blur → sharp); finished words leave a faint tint that dissolves into the liquid over 1–2 s. No waves travelling between words.
* **Music + lyrics (19.10–19.14).** Bass drives large, slow movement of the field; phrase arrivals drive small local pushes; instrumentals calm the liquid to 30 % movement; choruses spread colour across the screen.
* **Palette (19.15–19.18).** From the album art (k-means of 4–5 colours, clamped for contrast), with alternative palettes per preset. Words stay white/off-white; per-word colours hurt reading.
* **Where (19.19).** Full background; a darker scrim behind the lyric area keeps contrast ≥ 7:1.
* **Controls (19.20, 19.28).** One "Liquid intensity" slider (Still / Subtle / Strong), Subtle by default.
* **Which look (19.21–19.24).** **Ink in water** (soft, organic, colours mixing) is the best fit and the cheapest to make beautiful (a low-resolution fluid or noise field, blurred, rendered at half resolution). Liquid metal and smoke as later presets.
* **Distraction (19.29).** Yes, highly reactive colour competes with lyrics. Keep reactivity low near the text.
* **Realistic, not artificial (19.27).** Low resolution + blur + slow motion + no hard edges + a little film grain to hide banding.
* **Experiments before deciding (19.30).** Build three 60-second prototypes on the same two songs (one calm, one fast): (a) blurred-art drift, (b) ink field reacting to bass, (c) ink field + phrase pushes. Rate readability at 2 m, distraction, and "would you leave it on" with the owner and three friends; measure CPU/GPU against the budget.

## 20. Lyrics presentation and sync

* **Standard view (20.01).** Yes: the existing scrolling lyric view stays the default and the fallback.
* **Highlighting (20.02–20.03).** Line by default; word highlighting only with word-timed lyrics (enhanced LRC from a local file); a smooth fill sweep across the line otherwise. Active word: brightness + slight weight change, no glow.
* **Position, past, next (20.04–20.06).** Active line centred vertically in its area; previous line readable at 40–50 %; next line visible at 60 % (in the line view, not in constellations).
* **Seek and scroll (20.07–20.09).** Click a line to seek (exists). Scrolling detaches following; a "Back to now" chip returns, and it re-attaches automatically after 5 s.
* **Background vocals, vocalists, duets (20.10–20.12) [B: Apple Music Sing].** Apple animates background vocals separately in a smaller font and puts duet singers on opposite sides. WinOrbit can only do this when the lyric file marks the parts (TTML-style data is rare in free sources). Support it when present; don't guess.
* **Translations (20.13–20.14).** Only from the user's own file or the source; a smaller line under the original, animated together.
* **Size, lines, offset (20.15–20.17).** Yes to all three; offset ±5 s in 0.1 s steps, remembered per track.
* **Sync editor and imports (20.18–20.19).** Import `.lrc` files (planned in [03 §29](03-design-and-music.md#29-lyrics-sources-accuracy-synchronisation)). A tap-to-sync editor (press Space on each line while it plays) is a small, useful feature for fans; later.
* **No lyrics (20.20).** Switch to the instrumental layout automatically with a quiet "No synced lyrics for this song".
* **Estimated timing (20.21).** Always labelled "estimated" in the lyric info.
* **Wrong lyrics (20.22).** A "Wrong lyrics?" button: try the next match, adjust offset, or hide lyrics for this track (remembered).
* **Instrumentals (20.23).** Art grows, a calm visual runs, "♪ instrumental" for breaks over 8 s.
* **Explicit and clean (20.24–20.25).** Optional "soften explicit words" that masks a short built-in list (f**k). No guarantees: free lyric sources don't mark explicit lines.
* **Turn off retrieval, podcasts (20.26–20.27).** Lyrics on/off separately from the visuals (already opt-in). Spoken word: the visuals respond to loudness; no lyrics.
* **Essential for premium (20.28).** Correct match, stable sync, readable at a distance, graceful failure, offset control.

## 21. Visualisers beyond lyrics

**What to ship (21.01–21.28) [Inference + C: competitor and reel survey].**

| Visualiser | Verdict |
|---|---|
| Frequency bars (21.01) | **Overused**: every competitor has one. Keep only the island's tiny equaliser |
| Waveform (21.02) | Maybe, as the progress line only (real waveforms need the audio file, which media sessions don't give) |
| Thin mirrored music line (21.03) | **Yes**: WinOrbit's Music line already exists; make it the visualiser for the Minimal preset |
| Circular / orbital around the art (21.04–21.05) | **Yes**, one: a soft ring around the art that swells with bass, fits Orbit |
| Liquid metal, aurora, particles, starfield, geometric (21.06–21.10) | Aurora: yes (one preset). Particles and starfields: only as Celestial's atmosphere. Liquid metal and geometric: later |
| Ink in water, pulsing gradients (21.11–21.12) | **Yes**: the liquid background (§19); pulsing gradient is the low-cost version for weak GPUs |
| Glowing border around the monitor (21.13) | Yes, optional: a soft edge glow inside Music Mode's window. A glow around the *whole desktop* while you work: no |
| Reactive background lighting, clock visualiser (21.14–21.15) | Background: covered by liquid. Clock whose digits pulse with bass: a fun Night preset detail |
| Distorting/pulsing art (21.16–21.17) | Subtle scale pulse ≤ 2 %; no distortion of the art (it disrespects the artwork) |
| Combining several (21.18) | At most two: one background + one foreground |
| Sensitivity, count, size (21.19–21.21) | One sensitivity slider; the rest fixed per preset |
| Tempo and energy adaptation (21.22–21.24) | Yes from loudness and onset rate; fade to rest after 1 s of silence |
| Per-genre visualisers (21.25) | No: Windows' media session has no reliable genre |
| Original visualiser (21.27) | **"Glass ripple"**: the music makes the liquid lens itself ripple, so the scene looks like it's seen through the island's glass. Only WinOrbit has that lens |
| Core vs experimental (21.28) | Core: music line, ring, liquid, aurora. Experimental: starfield, metal, glass ripple until measured |

## 22. Backgrounds

Most of this is answered in [03 §31](03-design-and-music.md#31-music-mode-backgrounds). Additions:

* **Sources (22.01–22.10).** Current wallpaper (blurred snapshot, including Wallpaper Engine/Lively via the existing capture), static image, MP4 video, solid colour, gradient, album art (blurred and extended), generated from album art (liquid). **GIF: no** (huge memory per frame; convert to MP4). Built-in backgrounds: a small set (5–6) of WinOrbit-made gradients and textures, no imported art.
* **Separation (22.11–22.14).** Background and lyric style are separate choices; every lyric style works on every background; live wallpapers can sit behind constellations.
* **Adjustments (22.15–22.18).** Blur, brightness, saturation, motion speed: four sliders, per preset.
* **Music reactions (22.19–22.20).** Gentle zoom (≤ 2 %) with intensity: yes; bass distortion of a photo: no.
* **Album tint and auto-darkening (22.21–22.23).** Yes: an album-colour tint over any background (optional), automatic scrim behind lyrics, text colour chosen by measured contrast.
* **Per preset, per monitor, transitions (22.24–22.27).** Per preset yes; per monitor no (one Music Mode monitor). Track changes cross-fade over 800 ms; "liquid dissolve" (noise-masked cross-fade) for the liquid presets only.
* **Genre switching (22.28).** No (no genre data).
* **Independent from the desktop wallpaper (22.29).** Yes: Music Mode never changes the Windows wallpaper.
* **Premium with no imported wallpaper (22.30).** Yes: the album art alone, blurred and extended with a soft liquid motion, is enough. That's the default.

## 23. Presets

**The answer (23.01–23.30) [Inference; owner decides after prototypes].** Five is a good *maximum*, not a target. Presets should differ by **experience**, and each must pass the admission test in [03 §32](03-design-and-music.md#32-the-five-proposed-presets).

| Proposed preset | Experience | Layout | Lyrics | Background | Status |
|---|---|---|---|---|---|
| **Album Glow** (was "Album Pulse") | The default: calm, readable, works with every song | Lyrics | Line view | Blurred art, slow drift | Ship first |
| **Minimal Mono** | Black and white, huge clock, low power, Reduced Motion friendly | Clock & music | Line view | Solid black/off-white | Ship first |
| **Constellation** | Signature: the song draws itself | Lyrics | Constellation (droplets + bridges) | Dark album tint | Prototype |
| **Ink** (was "Midnight Flow") | Late-night, liquid colour moving like ink | Lyrics | Line or Rise | Liquid ink from the art | Prototype |
| **Orbit** | Words circle the art; WinOrbit's name made visible | Artwork | Orbit | Dark + ring visualiser | Prototype |
| Aurora | Ambient, no lyrics focus | Visual | Optional | Aurora | Candidate; may merge with Ink |

* **Overlaps (23.16).** Aurora and Ink overlap (both are moving colour); keep the one that tests better.
* **Neon cyberpunk, retro, anime, glass, cosmic (23.09–23.15).** Neon and retro: as *themes* of a preset (colours, font) later, not separate engines. Anime-inspired: that's the user's wallpaper, not a preset. Celestial/cosmic: a variant of Constellation.
* **What a preset contains (23.17–23.20).** Layout, lyric style, background type and settings, fonts, motion intensity, visualiser. Everything visual, nothing functional.
* **Previews, custom, sharing (23.21–23.25).** Live animated previews in Settings (rendered small and slow); duplicate-and-edit for custom presets; export/import as a small JSON file (same validation as themes); a community gallery much later, if ever.
* **Fixed collection (23.26–23.28).** Keep a small curated signature set; add a preset only if it's a genuinely different experience. A smaller set feels more premium.
* **Recognisably WinOrbit (23.29).** The glass/droplet language in every preset: condensing text, droplet nodes, lens ripple.
* **Flagship (23.30).** **Album Glow** as the default (it always works); **Constellation** as the flagship in marketing once it passes the test.

## 24. Album artwork

* **Shape and frame (24.01–24.06).** Default: a square card with 12–16 ep rounded corners, sitting in a thin glass frame with a soft shadow. Vinyl, cassette and CD styles: optional, later; vinyl is the one people ask for, and it can rotate slowly while playing.
* **Motion (24.07–24.08).** A barely visible float (≤ 4 ep over 8 s); a ≤ 2 % pulse with bass in reactive presets only.
* **Colour (24.09–24.12).** Extract 4–5 colours (done for the glass today); the art casts a coloured glow onto nearby glass; the whole desktop is affected only inside Music Mode; the blurred art background is the default.
* **Transitions (24.13–24.14).** Cross-fade with a slight scale (0.98 → 1) on track change; the art morphs continuously between the island and Music Mode (shared-element transition, also in [10 §11](10-island-motion-and-glass.md#11-island-morphing)).
* **Missing art (24.16–24.17).** A **generated cover**: a gradient from a hash of the title and artist with the title in WinOrbit lettering. Consistent per song, never a grey placeholder.
* **Override and colours (24.18–24.19).** Custom image per preset (not per track: too much work for little gain). Art keeps its original colours; only the surroundings follow the theme.
* **Most premium (24.20).** Big, sharp (decoded at display size), real shadow, colour bleeding into the glass around it.

## 25. Immersive and cinematic experiences

* **Fullscreen, always-on, lock-screen look (25.01–25.03).** Fullscreen: yes. Always-on desktop composition: as an optional desktop-set mode later. A lock-screen-*inspired* view (huge time + music): yes, as the Minimal Mono preset; **never** replacing Windows' secure lock screen.
* **Idle activation and exit (25.04–25.06).** Optional "start after N minutes of no input while music plays", off by default; any key or mouse move returns to the desktop (like a screensaver, but Esc only closes, other keys pass through to controls).
* **Time, weather, day/night (25.07–25.09).** Time and date yes; weather effects only as a subtle tint (rain = cooler tint) if weather is on; day/night changes the scrim darkness.
* **Late night (25.10–25.11).** Lower Music Mode's own brightness (scrim) after a chosen hour; never change the monitor's hardware brightness without asking. **OLED care:** slowly drift static elements (clock, title) by a few pixels every few minutes, and dim them after 10 minutes without changes.
* **Hide static elements (25.12).** Yes (Clean view).
* **Monitors and TVs (25.13–25.16).** Choose which monitor; a TV connected as a display works the same way. Different parts per monitor: no.
* **Island control while cinematic (25.17).** Yes: media keys and the island on another monitor control playback without disturbing the scene.
* **Screenshots and recordings (25.18–25.20).** "Clean screenshot" button (hides controls, saves a PNG of the Music Mode window only); short recordings via the existing screen recorder, scoped to the Music Mode window.
* **Room lighting (25.21–25.22).** Not now. Local-only options exist (Windows' Dynamic Lighting API for RGB devices; OpenRGB) but each needs its own research and testing on hardware the owner doesn't have. Park as an idea.
* **Striking from across the room (25.23).** Big type (time ≥ 15 % of screen height in Clock presets), strong colour field, dark surroundings, one bright focal point. That is why the reels use dark rooms: contrast does most of the work (§73 in [14](14-feature-decisions-and-inventory.md#73-the-music-reference-collection)).
* **Immersive vs animated wallpaper (25.24).** Immersion = everything on screen is *about this song*: its art, its words, its rhythm. A wallpaper is about nothing in particular.

Sources: [Apple Newsroom: Apple Music Sing](https://www.apple.com/newsroom/2022/12/apple-introduces-apple-music-sing/) and [TechCrunch's description](https://techcrunch.com/2022/12/06/apple-music-is-getting-a-new-karaoke-like-feature-apple-sing); [Microsoft Learn: Loopback recording](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording); [LRCLIB](https://lrclib.net/); [Enhanced LRC example in Namida's docs](https://www.mintlify.com/namidaco/namida/playback/lyrics); [WCAG 2.2: Three flashes](https://www.w3.org/WAI/WCAG22/Understanding/three-flashes-or-below-threshold.html); the owner's inspiration collection (private, summarised in the inventory).

**Reference check (22 Dec 2026).** All 359 saved references were reviewed for this. Lyrics are the most repeated feature: several apps show one big word at a time, a stacked karaoke block, a word ring or a thin serif look, often over audio-reactive wallpapers. Takeaways used here: offer a few lyric styles on one timeline; stack words when singing speeds up rather than speeding the animation; tint a soft edge glow from the album art (off in games); answer "is it free" and the system support on the first screen of any promo.
