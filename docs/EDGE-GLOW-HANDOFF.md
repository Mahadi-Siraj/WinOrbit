# WinOrbit screen glow and island greetings

> **History.** This describes one round of work from December 2026 on the `feat/first-light` branch. That work was reviewed, corrected and shipped in 3.0. Versions, test counts and next steps below are from that time; for today see the [roadmap](ROADMAP.md) and the [developer guide](DEVELOPER-GUIDE.md).

See the [spring glow update](SPRING-GLOW-HANDOFF.md) for the current animation, controls and test results. The following report covers the earlier prototype.

## Outcome

The [First Light branch](https://github.com/Mahadi-Siraj/WinOrbit/tree/feat/first-light) now has native Windows screen-edge feedback, editable launch and wake greetings, and a [standalone interactive study](edge-glow/index.html). The glow is a brief sweep of light along the display perimeter. The centre stays clear. There is no added sound or continuous music visualizer. Existing notifications, cards and timer sounds keep their own behaviour.

The starting point for this work was `811a27b`. The branch builds on the unreleased `liquid-glass` work at `67bf689`. See the [earlier handoff](FIRST-LIGHT-HANDOFF.md) for the welcome gallery, notification and AI changes that came before this feature. The separate consent and recovery branch has its own history. No merge, version bump or release was made. The unsigned preview still identifies itself as 2.0.0.

| Revision | Change |
|---|---|
| [66a4031](https://github.com/Mahadi-Siraj/WinOrbit/commit/66a4031) | WPF rendering, event integration, settings, previews, greetings, privacy and user guides, decision tests and WPF tests. This is the application source in the portable preview. |
| [519137a](https://github.com/Mahadi-Siraj/WinOrbit/commit/519137a) | Fixed the high-DPI test expectation and added an 800 × 600 case. The renderer already capped the glow correctly. |
| [3c55acd](https://github.com/Mahadi-Siraj/WinOrbit/commit/3c55acd) | Exercised real off-screen Windows handles, replacement and automatic cleanup. Windows CI passed all 954 tests. |
| [a54958d](https://github.com/Mahadi-Siraj/WinOrbit/commit/a54958d) | Added the standalone HTML study and offline browser checks. Later documentation commits leave the tested app and test code unchanged. |

## How to try it

1. Quit other WinOrbit copies from the tray. Extract the Windows x64 preview to a fresh writable folder, keeping `portable.flag` next to `WinOrbit.exe`. Run the executable. The adjacent `Data` folder stores portable preferences. Operating system integrations and Windows Credential Manager are still shared with the Windows account.
2. Keep the Dynamic Island visible. Go to **Dynamic Island → Screen glow → Try a colour**. The nine previews work while the automatic switch is off. Previewing does not change power, radios, media, alarms or an AI service. There is also a glow switch on the last setup step.
3. Enable **Screen glow** for automatic feedback. The first aqua sweep confirms the choice. Adjust **Intensity** between 10% and 100%. The default is 55%. Open **Choose events and checklist time** to set preferences. Power, connections, work and reminders are selected initially. Music and daily checklist each require an additional opt-in. The underlying island alert and feature settings still apply.
4. Open **Dynamic Island → Island greetings**. Use **Try it** with the island collapsed. Startup and wake have separate switches and fields. All automatic effects, including both greetings, start off. Normal launch and quiet startup qualify for the launch greeting. To greet at sign-in after boot or restart, separately enable **Settings → Start with Windows** on the copy you plan to keep.
5. For the browser study, open the local HTML file in a modern browser. Select a moment, adjust intensity and motion, or type a greeting. **Fill window** expands the illustrated desktop. Left and right arrows change the moment, R replays in expanded mode and Escape exits. The browser study and companion motion clip illustrate the colour and timing with sample events. The artwork, labels and clock are illustrative. The Windows app uses your desktop and existing island UI.

## Event behaviour

| Input | Effect and boundaries |
|---|---|
| Connect AC power | Aqua into mint. An already full battery gets green. |
| Reach 100% on AC | Green. Disconnecting at 100% or with an unknown level is quiet. Disconnecting below full gives a warm reverse sweep. |
| Battery crosses 20% or 10% downward | Coral reverse sweep while on battery. A skipped percentage still counts. Repeated values and invalid readings stay quiet. |
| Wi-Fi or Bluetooth | Cool blue on connection. Warm reverse sweep for disconnection or radio-off. Delayed drops recheck state to reduce stale warnings after a quick reconnect. |
| Playing track changes | Short sweep from the existing cover palette, with a violet fallback. At most one every eight seconds. The effect does not listen to audio. |
| Work finishes or needs attention | Green for a completed live activity or coding session. Amber when attention is requested. A live activity that finishes or needs attention with the explicit `error` icon gives rose. |
| AI request fails | Rose after an attempted WinOrbit chat request reports failure. User cancellation and local setup checks stay quiet. External agents must report an event WinOrbit understands. No screen reading, transcript inspection or inference from wording. |
| Calendar, reminders and timers | Amber when a calendar reminder becomes due or a countdown finishes. Green when a focus session or break ends. These events indicate a time was reached. The current model has no acknowledgement record for a missed alarm. |
| Optional checklist | At the selected local hour, initially 18:00, amber plus a count for unfinished, nonblank items in visible Tasks widgets. Items have no deadline field. A count avoids inventing overdue status or showing private task text. The check runs on the existing island minute tick. If it can’t be shown at that hour it waits for the first free moment the same day. Its once-per-date guard is saved in `data.json` (`CheckedOn`). |

## Implementation notes for the next maintainer

- `Core/Models.cs` adds `AppSettings.Feedback` with safe defaults for old settings. `Shell/Pages/FeedbackSection.cs` builds the controls. `DesktopPages.cs` and `Welcome.cs` expose them. All these paths are under `src/WinOrbit`.
- `Island/FeedbackRules.cs` contains the battery rules, task counting, visibility checks, greeting text, queue and rate limiter. The 2.2-second cooldown allows a higher priority event to interrupt. Music has lowest priority and low battery, a reported error and full charge have highest priority. Automatic glow pauses for 3.5 seconds around launch and wake to let reconnects settle.
- `Island/IslandFeedback.cs` owns one set of subscriptions for all displays. `IslandController.Apply` updates listening and clears the active glow. Closing removes subscriptions and stops timers. The targets are the distinct monitors with a visible island. Existing event sources supply the data. No network request, new device polling loop or new runtime dependency was added.
- `Island/EdgeLight.cs` creates four short-lived, overlapping, transparent WPF strips per target monitor. Each strip is at most 62 scaled units deep, capped at one twelfth of the shorter physical side. A repeating colour brush moves along the edge. An opacity mask fades inward. The normal duration is 1.55 seconds scaled by the motion setting. Reduced Motion uses dimmer stationary light for 1.15 seconds. A new effect closes the previous strips. Expiry closes them 50 milliseconds after the effect.
- The strips use no-activation, layered, tool-window and click-through styles. Capture exclusion is requested through Windows display affinity, which depends on OS and capture software support. The visibility gate checks lock, display power, fullscreen, Windows quiet states, high contrast and active WinOrbit capture or text grab. Lock, screen-off and fullscreen transitions also clear a running effect. Previews respect the gate.
- `App.xaml.cs` requests startup after the island has been applied, skipping explicit page and action launches. `Services/PowerEvents.cs` forwards a Windows resume to the UI thread and exposes valid battery transitions. An unlock alone creates no greeting. The queue deduplicates resumes for ten seconds, waits for an unlocked display, delays delivery by 1.2 seconds to settle, and expires after ten minutes. An expanded, hidden or busy island may skip automatic delivery. The message uses the existing four-second peek.
- A blank launch field uses local time of day. A blank wake field gives “Welcome back”. The fields accept up to 48 characters. The formatter collapses whitespace and truncates imported long text at a Unicode text-element boundary. Custom text is stored in local settings and may be in backups. Anyone looking at the display may see it.
- `Services/DeviceEvents.cs`, `Services/AiChat.cs`, `Services/WinNotifications.cs` and the `IslandWindow` partials provide the remaining signals. See [the user guide](USER-GUIDE.md#screen-glow-and-island-greetings) and [privacy inventory](PRIVACY.md).

## Verification and outstanding checks

**[Windows CI on 3c55acd](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/50862975537) passed 954 of 954, with zero skipped and zero build warnings.** The previous First Light baseline had 938 tests. The first glow run caught one incorrect test assumption. A 1080-pixel short side at 150% scaling limits the strip to 90 pixels even though 62 scaled units would be 93. The revised test covers both limits. The next run passed 953 tests. The final run also covered the window lifetime.

- `tests/WinOrbit.Tests/FeedbackRulesTests.cs` covers old settings, power transitions, visibility, cooldown, task filters, default and custom text, resume deduplication, unlock and expiry.
- `tests/WinOrbit.Tests/EdgeLightTests.cs` checks bounds including portrait and negative coordinates, rasterizes all four green gradients to check inward transparency, verifies native window styles, and creates two successive sets of four off-screen windows. It checks inactivity, replacement, timed closure and removal from WPF presentation sources.
- The local Release build passed with zero warnings and errors. Nine decision tests passed locally. A self-contained single-file ReadyToRun x64 application was cross-published on Linux. Native testing ran on Windows CI. The distributed executable itself has not been launched on a physical Windows desktop.
- The offline Chromium test exercised nine moments at 320, 390, 768, 1024 and 1360 pixels, checked for overflow, verified the masks and timing, exercised expanded navigation, greeting text, reduced motion and replay, and saw no outgoing requests or page errors. No Windows hardware was changed. The 20-second H.264 study uses sample data and the browser renderer.

To repeat in a Windows checkout with the .NET 10 SDK, run the following from the repository root.

```powershell
dotnet build WinOrbit.sln -c Release
dotnet test tests/WinOrbit.Tests -c Release --no-build
```

With Node, Playwright and its Chromium available, run `node docs/edge-glow/check.cjs`. Set `CHROMIUM_PATH` for an existing browser executable. An optional directory argument saves five example images.

### Physical Windows acceptance pass

1. Back up settings and data in an existing install or use a fresh portable folder. Try the nine native previews on light and dark wallpaper. Check all island placements and shapes, portrait orientation, different scaling on adjacent displays and Every display. Look for a corner seam, clipped glow or movement between screens.
2. With another app focused, observe an automatic event. Check typing, pointer clicks at the edges, taskbar access and Alt+Tab. Repeat with reduced motion, high contrast, fullscreen and Windows quiet states. Verify there is no permanent overlay after expiry, disabling the feature or exit.
3. On an authorised test laptop observe real charge, full, early unplug, radio events, quick reconnects and media changes. Measure CPU and GPU impact at 4K before tuning the default intensity or duration. No hardware measurements have been made yet.
4. Test normal launch, sign-in, sleep and hibernation, wake while locked, a plain unlock, and a busy island. Check a custom greeting with emoji and blank fallback text. Confirm the two switches work separately with glow disabled.
5. Try a countdown, due reminder, one visible and one hidden checklist, and a deliberately reported test error. Check the screen shows only a count for unfinished tasks. Keep any private messages and personal credentials out of test captures.
