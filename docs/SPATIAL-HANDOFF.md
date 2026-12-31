# WinOrbit design and code health handoff

> **History.** This describes one round of work from December 2026 on the `feat/first-light` branch. That work was reviewed, corrected and shipped in 3.0. Versions, test counts and next steps below are from that time; for today see the [roadmap](ROADMAP.md) and the [developer guide](DEVELOPER-GUIDE.md).

Work is on [feat/first-light](https://github.com/Mahadi-Siraj/WinOrbit/tree/feat/first-light). The baseline was `b3bbcd6`. The Windows-tested application revision is [e7aafb0](https://github.com/Mahadi-Siraj/WinOrbit/commit/e7aafb08a85d016e1cf7e9f00a56c2bf133b721c). Subsequent handoff edits are documentation only. This is an unsigned development build of 2.0.0. No merge, release, new runtime dependency, new permission or settings migration.

## What changed for the person using WinOrbit

- The main window has a floating navigation dock, 11 original vector outlines and a single moving selection pane. The names always show: the dock is 212 pixels wide below 1,000 logical pixels and 248 above, and scrolls when the list does not fit. The profile picker is a keyboard button. Settings search is available above the page and via Ctrl+K.
- Home’s preview clock, current track, CPU, RAM and GPU are fed by the app’s existing services. Previous sample bars were fixed at 34, 58 and 21 percent. GPU absence is indicated by a dim meter and “n/a” in the System panel.
- Primary actions subtly follow the pointer. Pressing compresses the visual inside a stationary input target. Buttons, icon actions, theme choices, dialogs, switches, sliders and segmented controls use the shared physics infrastructure. Theme cards work with the keyboard.
- The dock, segmented controls, island tabs, Focus modes, search and launcher reuse a moving selection. Settings pages cascade the first few sections. Touch pulls at a page boundary have limited travel. Widgets lift and tilt during dragging, then settle without changing saved coordinates.
- On the island, new cards catch the light. An activity’s progress ring follows updates with a damped spring. A replacement activity or a countdown gets its own value immediately. Compact, expanded and notification states retain their existing logic.
- In advanced settings, the Liquid Glass Editor now demonstrates an isolated focus session. Start, Finish, Replay and Reset update the sample pill, bars, dial and glass. No real session starts. The editor toolbar’s separate Reset action still prompts before changing the theme.

## Engineering map

| Revision | Scope |
|---|---|
| `c8f39ec` | Native materials, response tokens, shared controls, dock, Home preview, launcher, widgets, activity feedback and shell |
| `04b571b`, `afb3e11` | Physics, contrast, subscriptions, geometry and WPF rendering tests. The second revision fixes a test type name collision. Use the pair when cherry-picking. |
| `e7aafb0` | Interactive editor, touch limits, keyboard theme selection, search adorner, visible-only activity work, opacity fixes, documentation and additional tests |

The stack remains C# 14, WPF and .NET 10. Start in `Design/SurfaceTokens.cs`, `Design/Controls.xaml`, `Design/ActionSurface.cs`, `Design/SelectionTrack.cs` and `Design/Springs.cs`. See [the design system](DESIGN-SYSTEM.md) for exact periods, damping ratios and material keys. This work extends the existing GPU glass effects and the fallback path. It approximates optics. The shader bytecode and the opt-in Live glass capture policy are unchanged. The reflection is clipped to a one-pixel border. Fonts and accent choices remain theme-driven.

`SelectionTrack` places a single highlight on a non-interactive canvas. It gets position and extent from the arranged controls. The canvas does not set the parent’s desired size. A hidden or initial selection snaps. The controls still own focus and activation. Keep `Kit.Segmented` and the wallpaper screen picker in sync if changing the container structure.

`ActionSurface` binds to the templated button’s IsPressed property. It allocates transforms on demand for the child only. Primary follow is capped at 2.4 × 1.5 logical pixels before spring response. The new responses use unit mass, analytic integration and the existing animation pacing setting. New interactions respect WinOrbit Reduce motion, Windows animation effects and high contrast. Existing color fades and data-driven displays have their own timing.

## Reliability and performance

- Launcher selection used to rebuild every row and reacquire icons on each arrow or hover. It now updates two indicators and the shared pane. A changed query still rebuilds results. A late app-index refresh checks its launch session. Moving away from a pending confirmation disarms it.
- Settings search only builds the page hierarchy for indexing. It skips page activation, preview timers and watchers. Arrow navigation reuses the rows. The result outline is a temporary non-interactive adorner, so it never replaces a section’s theme brush or changes layout.
- Entering an active page twice no longer duplicates subscriptions. Home releases previous subscriptions before rebuilding. Its focus summary follows page lifetime. The equalizer only runs its animation loop while loaded, visible and playing. Hidden island or card states stop compact music sampling. The audio-level loop uses a read-only span in place of a per-tick array.
- Widget opening and island reappearance no longer hold opacity through a completed animation. A captured drag now has a cleanup path on capture loss. The spring engine uses a value-type lookup key and removes a completed spring before writing the final value so a property callback can retarget safely. Delayed entrances use the same render loop.
- Base accent text chooses black or white at 4.5:1 minimum. A test exercises 4,096 RGB combinations. The hover fill shifts away from the label color. Final contrast over arbitrary wallpaper, highlights and transparency still needs visual checks.

## Verification

[Windows Release build and test log](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/51094928336) for `e7aafb0` recorded **1,034 passed, 0 failed, 0 skipped, 0 build warnings and 0 errors**. The previous baseline was 1,022. The 12 new cases are in `tests/WinOrbit.Tests/SpatialSurfaceTests.cs`.

The Windows tests load the compiled resource dictionary, create the native dock and controls in light and dark, render them to WPF bitmaps, check pixel variation, measure layout, check unequal selection sizes and replacement, and verify search highlighting, page lifetime and inactive equalizer behavior. Motion tests simulate 60, 120 and 144 Hz. The release response peaks 9–12% beyond the requested change, not 9–12% of the button’s size.

The Linux workspace cross-built and published the Windows executable. A broad local test selection hit missing Windows C++ libraries. A portable subset passed 21 checks locally. The complete Windows job above is the authoritative run. No live Windows desktop, touch digitizer, GPU frame-time measurement or power trace was available. Bitmap assertions do not establish subjective polish.

To reproduce on Windows with the .NET 10 SDK, run from the repository root.

```powershell
dotnet build WinOrbit.sln -c Release
dotnet test tests/WinOrbit.Tests -c Release --no-build
```

## Code health assessment

The [follow-up engineering review](HEALTH-HANDOFF.md) records the updated score, new tests and remaining manual checks. The figures below describe the previous revision.

**7.8/10** is the mean of five engineering judgments. It is a review score, not a coverage or performance statistic.

| Area | /10 | Basis |
|---|---:|---|
| Build and regression safety | 9 | Full Windows suite and native WPF checks pass. Full desktop behavior is still a manual gate. |
| Structure and reuse | 8 | Central tokens and reused visual templates. Several large classes still combine rendering, input and services. |
| Responsiveness | 8 | Avoided repeat list construction and hidden animation work. Hardware cost has yet to be measured. |
| Accessibility and visual QA | 7 | Keyboard paths, reduced motion, bounded effects and contrast tests are present. Narrator, high DPI and composited backgrounds need manual review. |
| Maintainability and diagnostics | 7 | A scan of 140 tracked application C# and XAML files found 78 empty catch blocks and 25 async-void methods. Some handle cancellation or best-effort Windows integration. Each requires context before removal. |

The application scan counted 41,334 lines across those files. `Widgets/Widgets.cs` has 1,548 lines and `Island/IslandWindow.xaml.cs` has 1,397. Split by responsibility when touching these areas. Prioritize silent failures that leave a broken user action or lose data. Preserve intentional fallbacks. No claim is made that every screen was individually redesigned or every defect removed.

## Next checks on Windows

Use a disposable writable portable directory. Quit any other WinOrbit instance first. Keep portable.flag next to the executable. Windows integrations and Credential Manager remain account-wide. Follow AGENTS.md for backup and restore before using an existing profile.

1. Check the dock above and below 1,000 logical pixels, the minimum 880 × 580 window, large fonts and 100%, 150% and mixed DPI. Verify keyboard selection, Ctrl+K, Tab, Space, Enter, profile switching and Narrator.
2. Try light, dark, palette, bare and Black looks over bright and dark wallpapers. Check touch overscroll, rapid page changes, picking a theme and restarting a demo mid-spring. Compare hardware and software rendering.
3. On each island edge and shape, switch tabs rapidly. Use built-in previews, including `glow music left`. Confirm that motion is suppressed appropriately under Reduce motion and Windows settings. Leave real radios and power controls untouched.
4. Drag an unlocked widget between monitors, interrupt capture and change opacity after reappearance. Check that settings persist and the drop point stays stable.
5. Run the repository's bench tools on the same PC before and after. Record idle CPU, memory, render cadence and p95 frame gaps with the shell open, hidden in the tray and while playing music. Use `WINORBIT_FRAMES=1` for the existing frame probe.

The [reusable design brief](WINORBIT-DESIGN-BRIEF.md) gives the next assistant the product intent and engineering constraints.
