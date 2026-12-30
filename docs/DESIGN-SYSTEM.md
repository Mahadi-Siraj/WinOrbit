# Design system

The sizes, colours, type and motion WinOrbit's UI is built from, read from the code on 11 December 2026. Use these for anything new, so it looks like it belongs. The design bar is high on purpose: a widget or panel that looks generic gives people a reason to pick another app.

Where the values live: `Design/ThemeEngine.cs` (colour resources), `Design/Controls.xaml` (control styles), `Widgets/WidgetLook.cs` and `Widgets/WidgetView.cs` (the widget look and grid), `Island/IslandFeel.cs` and `Design/Springs.cs` (motion), `Design/Physics.cs` and `Design/Touch.cs` (touch).

## Rules first

* **Never hard-code a colour.** Use the theme's resources (`T.*`, `G.*`) with `SetResourceReference` or `{DynamicResource}`, so every theme, palette, dark and light mode, and the readability guard all apply.
* **Check dark and light.** Every new surface gets looked at in both, over a bright and a dark wallpaper (`/winorbit-ui-check`).
* **Glass is a material, not a colour.** Controls use the glass brushes (`T.Rim`, `T.Sheen`, `T.CardGlass`…), not flat `T.Card` plus `T.Stroke`.
* **Motion goes through the island's feel and `Springs`.** No new hand-tuned spring numbers, and Reduced Motion must snap everything.
* **Island changes work on all four edges and every shape.**

## Colour resources

Set by `ThemeEngine` on every theme change. Values are `dark / light`; *alpha* means the same colour made see-through.

| Key | What it is for | Value |
|---|---|---|
| `T.Text` | Main text | The theme's (or palette's) text colour |
| `T.Text2` | Secondary text | `T.Text` at alpha 0.70 / 0.68, raised per look if needed for 4.5:1 |
| `T.Text3` | Hints, captions | `T.Text` at alpha 0.50 / 0.60 (was 0.46 / 0.48, below 4.5:1), raised per look if needed; never above `T.Text2` |
| `T.Accent` | The accent | The theme's accent |
| `T.AccentSoft` | Accent wash behind selected things | accent at alpha 0.20 / 0.16 |
| `T.AccentHover` | Accent under the pointer | accent mixed 9 % away from the chosen label colour |
| `T.OnAccent` | Text on accent | white when its contrast with the base accent is at least 4.5, otherwise black |
| `T.Card`, `T.CardHover`, `T.CardPressed` | Flat card fills | white at 0.055 / 0.095 / 0.04 (dark), white at 0.62 / 0.82 / 0.5 (light) |
| `T.Input` | Text boxes | black at 0.24 / white at 0.72 |
| `T.Stroke`, `T.StrokeStrong`, `T.Divider` | Lines | white 0.09 / 0.18 / 0.07 (dark), black 0.08 / 0.16 / 0.07 (light) |
| `T.Track` | Slider and meter tracks | white 0.14 / black 0.12 |
| `T.Danger`, `T.Good`, `T.Warn` | Status | `#FF7B72` / `#C42B1C`, `#6FDB9A` / `#107C41`, `#FFC86B` / `#9A5B00`, nudged towards white/black on a look whose tint would drop them below 4.5:1 |
| `T.WindowTint`, `T.Popup` | Window backdrop tint, solid menus and pop-ups | From the glass tint (palettes keep their own background) |
| `T.Rim`, `T.Sheen`, `T.Inset`, `T.CardGlass`, `T.Gloss`, `T.Wash`, `T.WashStrong` | Glass on controls: lit rim, top sheen, groove, card fill, gloss over accent, washes | Frozen gradients built per theme |
| `G.Tint`, `G.TintSmoked`, `G.TintSolid`, `G.Stroke` | Glass surfaces (island, widgets) | The glass tint at the readable opacity, at least 0.86 for Smoked, opaque for Solid |

**Subject colours** (`Design/SubjectColours.cs`): what the island says about a thing is drawn in that thing's colour, `T.Own.sound`, `.brightness`, `.music`, `.timer`, `.download`, `.files`, `.calendar`, `.study`, `.work`, `.business`, `.water` and `.ai`. Use these, not `T.Accent`, for bars, rings and icons on the island: an accent taken from the wallpaper can be white. The user can change each one in Master mode. A tracker of the user's own takes one of ten of them (`Trackers.Colours`), kept by its key, so it follows the theme and Master mode too.

Every text colour keeps at least 4.5:1 on the window tint and on a card, in every built-in look, light and dark (`ThemeEngine.TextAlphas` and `StatusColours`; checked by `TextContrastTests`).

**Readability guard.** If the wallpaper is too bright for dark glass (or too dark for light glass), `ThemeEngine` quietly thickens the tint until text contrast is safe. Don't fight it with your own opacity.

**Surfaces.** The island and widgets can be Glass, Gradient, Smoked, Solid or Black (Appearance › Glass › Surface). New UI must read well on all five.

## Surface and interaction tokens

`Design/SurfaceTokens.cs` defines the desktop controls. Island geometry still follows the user’s Calm or Lively setting. The native glass shaders and wallpaper blur continue to use each individual theme’s strengths. `T.Dock`, `T.Rim`, `T.Selection`, `T.SelectionRim` and `G.Border` use diagonal light. `G.Glint` is a frozen radial template, cloned once on first use per surface and reset when the theme changes. The moving reflection only covers the one-pixel rim. Black suppresses it.

| Response | Period (s) | Damping ratio | Use |
|---|---:|---:|---|
| Press | 0.15 | 0.94 | Contact |
| Release | 0.32 | 0.57 | Button release and widget tilt recovery |
| Follow | 0.19 | 0.88 | Pointer movement and page pull |
| Selection | 0.34 | 0.72 | Active pane position |
| Reflow | 0.39 | 0.82 | Active pane size and section entrance |
| Lift | 0.42 | 0.68 | Widgets and dialogs |

For unit mass and period T, angular frequency ω = 2π/T, stiffness k = ω² and damping coefficient c = 2ζω. Periods scale with `Motion.TimeScale`. Primary actions follow up to 2.4 × 1.5 logical pixels. Selection geometry follows the arranged controls. The first six visible sections can trail each other by 26 ms. WinOrbit Reduce motion, Windows animation effects off and Windows high contrast suppress the new movement.

## Widget grid and look

| Token | Value |
|---|---|
| Grid unit | 160 px |
| Gap | 16 px |
| Sizes | Small 160 × 160 · Medium 336 × 160 · Wide 512 × 160 · Large 336 × 336 (`WidgetSizes`) |
| Inner margin | 16 px for every widget (`WidgetView.Inset`) |
| Island corner radius | 22 by default (`IslandSettings.CornerRadius`) |

Build widget content from `WidgetLook`, never from bare `TextBlock`s:

| Helper | Gives |
|---|---|
| `Head(label, right?)` | The header: a 6 px accent dot, 8 px gap, the label in spaced capitals, an optional right-hand value; 10 px below it |
| `Caps(text, size = 10.5)` | A label in spaced capitals, in the lettering's caps weight |
| `Data(text, size = 11.5)` | Data in the monospaced font (`Cascadia Mono, Consolas, Courier New` in the HUD lettering) |
| `Big(size)` | Big light numerals, line height 1.02 × size |
| `SegmentBar` / `Lit(percent, cells)` | Segmented HUD meters: no cell at 0 %, at least one above 0 %, all at 100 % |

**Lettering follows the clock** (Widgets › Match the clock's lettering), so one desktop reads as one design:

| Lettering | Used with clock styles | Fonts |
|---|---|---|
| HUD (default) | everything else | theme font, monospaced data, light figures |
| Terminal | Mono, Dot matrix | monospaced everywhere, no letter-spacing in caps |
| Condensed | Poster, Label, Heavy, Script, Week | Bahnschrift (SemiCondensed text, Condensed figures) |
| Airy | Orbit, Hairline, Spaced, Story | Segoe UI Variable (Text, Display for figures) |

**Bare widgets** (no glass card) take their text colour from the wallpaper under them and get a soft shadow (`W.BareShadow`). Test them on light and dark wallpapers.

## Motion

The island's motion comes from its **feel** (Settings › Dynamic Island › Motion). Read it through `Feel` and use its numbers for every change of size.

| | Calm (default) | Lively |
|---|---|---|
| Open the panel (response / damping) | 0.5 / 0.9 | 0.46 / 0.82 |
| Grow into a card | 0.44 / 0.9 | 0.4 / 0.8 |
| Fit the capsule to its content | 0.42 / 0.95 | 0.4 / 0.88 |
| Draw back in | 0.42 / 0.92 | 0.36 / 0.9 |
| Content | blurs away, then focuses in from an 8 px blur after 60 ms, fades over 230 ms | pops in, fades over 170 ms |
| Droplet swell on arrival | 0.4 of full | full |
| Spring-back after a tap | damping 0.66 | damping 0.46 |

* `Springs.To(target, property, value, response, damping)` keeps the current speed, so motion can be redirected mid-way. `Springs.Kick` gives a wobble. The spring engine runs only while something moves. `Springs.From` starts a motion again from a given value.
* Everything that is switched off fades to 0.42 through its style; don't set an opacity by hand. A box to write in uses `Card.Inset` or `Field`, whose edge lights up while you type. Round buttons and switches use the `Focus.Round` ring.
* `Motion.TimeScale` (0.75× to 1.35×, from the theme's Animation intensity) stretches every duration and spring period. Never multiply a duration by `Motion.Intensity` itself.
* **Frame rate.** Anything that moves all the time follows the screen through `FrameLoop` (`Design/FrameLoop.cs`), never a `DispatcherTimer`, whose steps come out at about 16 a second. Read meters and sensors at most 20 times a second and let the drawing follow them smoothly. The loop stops when nothing moves or nobody can see it.
* **Reduced Motion** (`Motion.Intensity` = 0) snaps everything to its end: no springs, no lens flex, no light sweeps, no drifting backgrounds.
* **Control Centre:** one framed pane, one grid. While it shows, the pane gets extra frost (`T.Frost`) and a clear line round it (`T.FrostRim`). Everything stands on `ControlGrid`: six columns of equal units, 10 px between all of them. Every control comes in four shapes: a dot (one unit), a pill (two), upright (one by two) and a block (two by two); a slider is two, three or six units long, or upright, where the fill rises from the bottom with the icon on it. The pane is only as tall as the rows in use. With the text off, icons stand in the middle and the rows close up. While editing, the picked one has a 2 px accent frame and a white handle at its corner, the minus is a white 20 px disc on every theme, and a free unit shows a quiet ring with a plus; the tools take the header's place, so nothing below moves. Corners are half a unit everywhere (`ControlGrid.Radius`), so big and small pieces turn the same curve. Pieces are one quiet fill with a fine edge lit from above (`T.Cell`, `T.CellRim`), never glass of their own: glass on glass looked chopped, and 17 pieces reading the screen lagged behind it. Grey text on them is `T.CellText2`. Only what is on is bright: its disc turns `ControlTint.Lit` with the icon in its own colour (`ControlTint.Look`; every icon colour keeps at least 3:1 on it). Controls enter as a cascade (`QuickIntro`: fade plus a scale from 0.86, 22 ms apart, capped at 14 steps); a switch's colour blooms out from the middle of its disc.
* The blur only runs on a GPU (`BlurAffordable`); in software rendering it becomes a fade.
* **Finish:** the ring closes in 0.74 s in the thing's own colour, turns green, and the tick is drawn. Only for things that end by themselves.
* **Waiting for you:** the rim's light breathes (2.5 s a breath, 1 to 0.3) for eight breaths, then stays lit. Never a flash.
* **Something held over the island:** the glass grows at most 3 % towards it and never moves away. The drop is drawn in on a curve in 0.3 s and the glass gulps once.
* **Drop tiles:** the shelf draws in to a tray once, before a tile can be aimed at, and nothing moves after that; the glass doesn't stretch either. Tiles arrive in 0.15 s (scale from 0.92), are raised glass (`T.CardHover`, `T.StrokeStrong`, radius 14, gap 8) beside the sunken tray, and the side a drag comes in from always keeps. The one under the pointer leans up to 4 px in 0.12 s and takes the light; its hit area stays put. With Reduced Motion they are just there.
* **Carrying the island:** it lengthens up to 13 % with speed (spring 0.3 s, damping 0.6, calm 0.85) and glides to rest (0.5 s, damping 0.8, calm 0.92). The middle holds within 14 px and draws from 64 px. A throw starts at 350 px/s and carries 0.16 s of its speed. The centre outline fades in over 160 ms, its ring takes 0.62 s.
* **One Lap:** one 8 px dot with a 24 px tail, never a line or a glow. It leaves in 0.5 s, stops in 0.4 s (and dims to 35 %) when paused, and sweeps home in 0.6 s. In between it moves only when it has a whole pixel to go. Reduced Motion: one still step a minute, no tail.
* **Weather in the glass:** 46 flakes or 22 drops inside the closed island. Snow lies at most a few pixels deep along the bottom, so the time stays readable; white, with an ice blue rim on light glass. It answers to being carried, pointed at and each new minute's few flakes, comes to rest within seconds, and then nothing is drawn. Reduced Motion shows it already settled.
* **Scrolling:** the wheel glides to where it was sent (spring, 0.34 s; 0.14 s for a touchpad's small steps). Cards trail up to 13 px, more the further they are from the pointer, and the ends give up to 20 px. Instant with Reduced Motion.
* Never animate the layout size of anything big. A switch knob's width is fine; a panel's is not.

## The screen glow's ripple

* Rings, and nothing before them: they open in the middle at once (0.03 s) and are quick at first (a quarter of the way after 0.2 s), a fainter second one follows 0.17 s later, and both are past the corners when the light on the edges ends (2.1 s).
* Three colours: the event's own, a neighbour, and one from the other side of the wheel for depth. They melt into each other in the centre, never meeting in a point. News that asks for care (low battery, disconnect, attention, failure) stays warm all round.
* Charging has scenes of its own (3.7 s), and the user picks one. All share one clock: everything has arrived by 1.75 s, the figure stands still until 2.6 s, then it leaves in its own way. Each must be a different picture, not a recolour of another, and show the level by itself (a height, a count, a length, an arc) so that the figure only confirms it.
* The liquid ball: the ripple's second ring stays as a glass ball, liquid runs in to the battery's level by 1.4 s, the figure stands still for a second, and the ball boils away in separate bubbles that rise into the island. Small round bubbles, never one shapeless blob.
* A thin white edge keeps all of it readable on white and on black. White figures sit on dark smoke or deep liquid, and bubbles fade where they pass behind them. At most one at a time per screen.

**Shapes that move with sound** (`Design/Equalizer.cs`): 14 high beside text, up in about 35 ms and down in 200, coloured from the cover's first colour (bass) to its second (treble). Nothing switches on or off: a dot grows, a drop swells, so nothing can flash. Standing still they keep a shape: fuller while something plays, low when it is paused.

## Touch

`Design/Physics.cs` holds the tested maths (`RubberBand`, `Resist`, `Stretch`, `PressScale`, `SwitchLands`, `Velocity`, `Swing`: something hanging from a moving hand, at most 24°, still after about a second). Turn it on for standard controls from their templates with `d:Touch.Switch="True"` and `d:Touch.Slider="True"`. Give each control its own transform in code: a transform written in a template is shared and frozen.

## Glass and the liquid lens

* `GlassSurface` samples the blurred wallpaper (or live glass) for its own rectangle. Popups use `SampleWallpaper` and stay off live glass (`GlassSurface.InPopup`). Dialogs set `AllowLive = false` so they stay in screenshots.
* **Glass strength** (`GeneralSettings.GlassStrength`, 0 to 2, 1 = the look as made) is applied in one place, `ThemeEngine.Strengthen`, plus `SurfaceTokens.FrostFor` for the Control Centre's frost. Don't scale tint, blur or lens anywhere else.
* Curved edges are the `LiquidGlassEffect` pixel shader (ps_2_0, at most 64 arithmetic instructions). The liquid lens is `LiquidLensEffect` (ps_3_0). Both apply to the backdrop layer only, never to text, and both turn off under software rendering.
* The lens's rim follows Schlick's Fresnel (F0 = 0.04, glass in air): where the bevel turns steep, the glass reflects a sheen instead of showing more backdrop. A soft inner shadow sits a few pixels inside the edge on the side away from the light, and interleaved gradient noise (±½ of an 8-bit step) stops dark gradients from banding. All three scale with the rim-light strength.
* Learn shader techniques from Shadertoy, Inigo Quilez and course notes, but write the code yourself: most of that material is non-commercial or share-alike, which may clash with WinOrbit's GPL-3.0 licence. Credit the source in a comment.
* After editing a `.fx` shader, run `.\tools\compile-shader.ps1 <file>` and commit the `.fx` and `.ps` together.

## Icons

Line icons come from `Design/LineIcons.cs` and the Segoe Fluent Icons font (falling back to Segoe MDL2 Assets on Windows 10). Activities from other programs may only use the named set in [PIPE-PROTOCOL.md](PIPE-PROTOCOL.md).
