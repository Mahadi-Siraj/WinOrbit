# WinOrbit spring glow and code health

> **History.** This describes one round of work from December 2026 on the `feat/first-light` branch. That work was reviewed, corrected and shipped in 3.0. Versions, test counts and next steps below are from that time; for today see the [roadmap](ROADMAP.md) and the [developer guide](DEVELOPER-GUIDE.md).

## Start here

The [feat/first-light branch](https://github.com/Mahadi-Siraj/WinOrbit/tree/feat/first-light) includes this round of work on top of `846ad82`. The app and tests in the Windows preview are at `35cc025`. Further changes in this round document the results. See [the diff](https://github.com/Mahadi-Siraj/WinOrbit/compare/846ad82...35cc025) and the [earlier event and greeting handoff](EDGE-GLOW-HANDOFF.md). The earlier rendering description and download instructions describe the first prototype. The branch has no release or version change.

**Try the motion** in Dynamic Island → Screen glow. With the island visible, pick Charging or Music under Try a colour. Leave automatic alerts off for a device-free test. Change Start from to try the other three sides. Island edge follows placement at the midpoint of the chosen edge. The original bottom-centre launch is the default for both new and existing installations. Reduced Motion, Windows animation preferences and a theme with zero animation intensity still give stationary light. Check these first if the sweep is missing.

The [offline study](edge-glow/index.html) has slow playback and a Fill window button. A standalone copy and a 30 fps video accompany the preview. Both use simulated events. The clip shows a real-time bottom launch, a 0.4× replay with music colours, and more examples from different edges. The app responds to existing WinOrbit events and settings. There is no microphone input, new network service or keyboard hook.

## Changes and reasoning

- **a77dec1** replaces the simultaneous fade that made the old border look stationary. In `Island/GlowWave.cs`, the path uses the monitor's physical width and height and measures distance in half-perimeters. Two equal-speed fronts split at zero and meet at one. At normal speed they arrive after 0.84 seconds. The existing damped oscillator in `Design/Springs.cs` carries the arrival velocity into an overshoot, recoil and settle. Absolute-time sampling keeps the curve independent of frame rate. The whole effect lasts 2.1 seconds before theme scaling.
- **Rendering** lives in `Island/GlowBand.cs` and `Island/EdgeLight.cs` under `src/WinOrbit`. A travelling white highlight rides over the event colour. An inward mask leaves a fine edge and a wider soft falloff. The scale transform is anchored on the outer edge so the rebound grows into the display. The four click-through WPF strips start together after all windows exist. Stops and transforms are reused on subsequent frames. Existing screen, fullscreen, capture and quiet-state gates still apply. Existing island greetings are independent.
- **c0a1eb1** aligns the browser sampler with the native curve. Intensity now continues changing through the upper end of the slider. Browser slow motion is for inspection. Changing this preview never changes the installed app.
- **882729e** replaces the Bluetooth lifetime flag, which remained true after disabling alerts, with a session for each watcher pair. Device identity and transition revision invalidate late connection callbacks and battery lookups after fast reconnects or device ID reuse. Links are released outside the lock. Radio callbacks check current state after their delay. Stopping system alerts cancels pending mode timers.
- **35cc025** checks the Windows power request result before changing Keep awake state. Night light no longer claims success if its registry key cannot be opened. Clipboard history checks registration, rejects malformed exclusion data, invalidates queued reads on shutdown or newer content, and yields during clipboard contention. Shutdown isolates individual cleanup failures, guards re-entry and releases device, audio, notification and other listeners. Removed unused XAML names, a redundant shutdown-mode assignment and an unused recording parameter. Made two fields readonly and replaced two full counts with existence checks.

## Evidence and follow-up

The local .NET 10 Release build had zero errors and warnings. The Windows suite includes geometry and spring tests, raster samples at launch, in transit, at impact, on recoil and at expiry for all four origins, plus off-screen native window replacement and disposal. Bluetooth tests simulate stale reads, reused IDs and late links. Health tests use fake power requests and check clipboard eligibility. The Windows results are linked below.

Run these from the root on Windows with the .NET 10 SDK.

```powershell
dotnet build WinOrbit.sln -c Release
dotnet test tests/WinOrbit.Tests -c Release --no-build
```

The browser check ran offline at 320, 390, 768, 1024 and 1360 pixels. It covers every cue, four directions, rebound, reduced motion, keyboard controls, greeting text, expansion, errors and network requests. Repeat with Node, Playwright and Chromium using `node docs/edge-glow/check.cjs`. Optionally set `CHROMIUM_PATH` to the browser executable.

The code review included Roslyn style and analyzer diagnostics and an XML scan of all four application XAML files. The review targeted concrete issues. Advisory suggestions such as making native declarations less visible or caching constant arrays remain. Named WPF template parts such as PART_Indicator are consumed by WPF and were retained. No blanket reformat or branch merge was performed.

The Windows x64 zip is an unsigned, self-contained, single-file build cross-published on Linux with ReadyToRun disabled. Its version is still 2.0.0. Automated CI exercises the Windows code. The packaged executable still needs a physical Windows pass for mixed DPI, colour and smoothness on 4K monitors, hardware transitions, wake and real focus behaviour. Verify that quitting mid-effect leaves no handles, and that opting out during a Bluetooth reconnect or clipboard retry leaves no late alert or history item. The checks cannot establish that every app bug has been removed.

**[Windows CI for 35cc025](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/50992914532) passed 970 of 970 tests, zero skipped, with zero build warnings and errors.** The previous glow baseline had 954 tests.
