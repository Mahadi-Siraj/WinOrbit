# Parts VI–VIII: architecture, liquid glass and graphics, performance

Answers to topics 34–47. Labels and sources are explained in [README.md](README.md). The measured repo facts are from 10 Dec 2026 (branch `liquid-glass`, uncommitted work included).

**Repo at a glance [Measured].**

| What | Count |
|---|---|
| Source lines (C# + XAML, excluding `obj/`) | about 37,100 |
| C# files | 111 |
| Test methods (`[Fact]`/`[Theory]`) | 448 |
| Test cases executed by `dotnet test` | 833 |
| NuGet packages in the app | 0 |
| Commits since 17 Nov 2026 | 105 |
| Uncommitted on `liquid-glass` | 51 files changed, +2,367/−568 lines, plus new folders (Capture, Game, Physics, Touch) |

**Largest files.**

| File | Lines |
|---|---|
| `Widgets/Widgets.cs` | 1,510 |
| `Island/IslandWindow.xaml.cs` | 1,376 |
| `Interop/Native.cs` | 1,029 |
| `Design/Controls.xaml` | 921 |
| `Shell/Pages/DesktopPages.cs` | 891 |
| `Island/MusicView.cs` | 845 |

---

## 34. Is C# + WPF + .NET 10 still right?

**Yes, for now [B + Measured].**

* **.NET 10** is the current LTS, supported to November 2028 ([Microsoft](https://learn.microsoft.com/dotnet/core/whats-new/dotnet-10/overview)).
* **WPF on .NET 10** got more Fluent styles, a unified clipboard API and performance work ([What's new in WPF .NET 10](https://learn.microsoft.com/dotnet/desktop/wpf/whats-new/net100)).
* Microsoft says it still invests in WPF. Independent guides describe it as "maintained, not advanced".

**What WPF gives the island (34.02).**

* Hardware-composed, retained-mode rendering.
* Rich layout and text.
* Pixel shaders (`ShaderEffect`, PS 3.0).
* Easy interop with Win32 and Windows Runtime APIs.
* A huge body of examples, which matters because AI writes better code for well-documented frameworks.

**WPF's limits (34.03–34.04, 34.12).**

* Shaders are limited to Pixel Shader 2.0/3.0: no compute, no multi-pass, a limited instruction count.
* No direct swap-chain control.
* Many animated elements cost CPU on the UI and render threads.
* It pulls in a sizeable runtime working set. Most of WinOrbit's memory is WPF's render engine and the driver (TEST-REPORT §1).

**The alternatives (34.05–34.10).**

* **WinUI 3** has better Composition APIs (real backdrop materials, expression animations), but needs the Windows App SDK — a NuGet dependency plus deployment complexity. A rewrite would cost months for no user-visible gain.
* **Avalonia** is cross-platform, which matters for the Mac/Linux "sister app" idea in memory. Its tooling is good, but window tricks (topmost, click-through, DWM) still need per-OS code.
* **C++/Win32 + Direct2D/DirectComposition** gives the lowest RAM (the ~13 MB class like Nova Island), but costs vastly more code and is harder for AI to get right.
* **Rust** gives similar RAM benefits, with a small Windows UI ecosystem.
* **Hybrid:** keep WPF and render the heavy surfaces (live glass, Music Mode particles) through D3D11 interop. **WinOrbit already does this** with `LiveGlass`. That is the right escape hatch.

**Myths about rewriting (34.13–34.15) [Challenge].**

* A native framework does **not** automatically make an app light. Scope and pausing do.
* Avoiding Electron does **not** guarantee quality.
* A Rust or C++ rewrite would trade WinOrbit's biggest assets (tests, features, AI fluency in C#) for RAM. **Not justified** unless RAM becomes the reason users leave and every in-WPF fix has been tried.

**What would justify a stack change (34.16).** All three of:

1. Measured user loss attributable to RAM or CPU.
2. A prototype showing the target stack meets a budget that WPF can't.
3. A migration plan that keeps settings compatible.

**Future .NET and the migration (34.17–34.18).**

* Stay on LTS releases (.NET 10 → 12). Upgrade in a branch, with the full test suite plus an idle benchmark before and after.
* The 1.4 migration to .NET 10 was validated by tests and start-up time (0.63 s per memory), but not on Windows 10 hardware.

**Hidden risks (34.19).**

* Undocumented APIs: `IPolicyConfig` for the default audio device, and the Night-light `CloudStore` registry blob.
* 89 empty `catch {}` blocks that hide failures.
* 26 `async void` methods.
* Single-monitor testing only.
* See §91–94.

## 35. Modularity

**Is it modular? (35.01–35.03) [Measured].** Moderately.

* Features are separate classes and files (`Services/*`, `Island/IslandWindow.*.cs` partials, `Capture/`, `Game/`).
* They meet through a static service locator, `Hub` (59 lines, about 880 `Hub.` references), which is **simple but couples everything to one global**.
* The island is one big partial class split into about 20 files. Its UI state is shared across them, which makes it hard to test.

**State, communication, MVVM (35.04–35.06).**

* `Hub` plus events is acceptable at this size.
* Strict MVVM is **not** worth a rewrite: the pages are built in C# (`PageKit`) and the logic lives in `internal static` functions with tests. That is a pragmatic, testable pattern.
* Rule going forward: **no Windows API calls inside UI files**. They go in a service; the UI calls the service.

**Separating concerns (35.07–35.10).**

* Windows integration belongs in `Services/` and `Interop/`.
* Rendering belongs in `Design/`.
* Settings live in `Core/Models.cs`, and are read by services, never written by them except through `Store`.
* Shared caches (album art, icons) must have size caps (§45).

**Fault isolation (35.11–35.13).**

* Every optional feature should start inside a try block that logs and disables **only that feature** ("Feature X failed to start and was turned off").
* There is a global `DispatcherUnhandledException` handler (`App.xaml.cs:106`).
* Add a per-feature "safe start" wrapper and a crash counter. After two crashes at start-up, the next launch is in safe mode (§59.22).

**Enforcing boundaries (35.14–35.15).** Architecture tests via reflection, for example:

* "nothing in `Island/` references `Microsoft.Win32.Registry`";
* "only `Interop/Native.cs` has `[LibraryImport]`" — a rule that already exists.

These turn AGENTS.md rules into checks that future AI sessions can't silently break.

**Abstraction and scale (35.16–35.18) [Challenge].** There is little over-abstraction (no needless interfaces or factories). The risk is the opposite: big partial classes and a global hub. It is scalable to about 2× its current size. Beyond that, the island needs splitting into controllers per area.

**A professional review and simplification (35.19–35.20).** A review would likely flag:

* the global `Hub`;
* the giant partial island class;
* silent catches;
* `async void`;
* forced GC;
* duplicated drawing code between widgets.

About 10–15 % of the code is probably simplifiable without losing features. Run `/simplify` per area, one area at a time, with tests.

## 36. The zero-dependency policy

**Is avoiding packages good? (36.01–36.03) [Inference].** Mostly yes, here.

* No supply-chain risk.
* Tiny installs.
* No licence obligations.
* No version churn.

The cost is re-implementing what libraries do well.

**What WinOrbit hand-rolls that a library does better (36.04, 36.11).**

* JSON parsing — **no**, it uses the built-in `System.Text.Json`.
* LRC parsing — small, tested, fine.
* Image codecs — Windows' own WIC, fine.
* **Risky hand-rolled areas:**
  * the `.ics` calendar parser: recurrence rules, time zones, DST (§53);
  * the expression calculator (safety);
  * custom COM interop declarations.

  These need the most tests.

**Evaluating a dependency (36.05–36.10).** Check:

* licence (MIT/BSD/Apache are compatible with GPL-3.0);
* maintenance (commits in the last 6 months, open CVEs);
* size;
* no network calls (read the code or test with TCPView);
* that `dotnet list package --vulnerable` stays clean.

**When to make an exception (36.12–36.14).** The zero-package rule is partly marketing, and that's fine: it is also a real trust feature. Allow exceptions only for **test-only** packages (xUnit already, FlaUI later), or for something security-critical and hard to get right, such as a well-known iCalendar library — after asking you, documented in DEVELOPER-GUIDE.

## 37. Event-driven design and background work

**What still polls [Measured, `src/`].**

| Item | Interval | Why |
|---|---|---|
| Lock keys (Caps/Num/Scroll) | **120 ms** (`DeviceEvents.cs:89`) | Windows sends a background app no "lock key changed" event. The only alternative, a low-level keyboard hook (`WH_KEYBOARD_LL`), runs in WinOrbit's own process but sees every keystroke typed anywhere, so WinOrbit avoids it for privacy |
| Keyboard language (only with 2+ layouts) | 250 ms | `WM_INPUTLANGCHANGE` goes only to the focused window |
| Media position tick | 1 s, only while media is visible | Interpolation |
| Classic-player levels | 1 s | Players with no media session |
| Clock | once a minute, on the boundary | — |
| Timers/focus | 1 s while running | — |
| Fullscreen settle | 60 ms debounce after move events | Event-driven |

About 114 timer creations in total; most are one-shot debounces.

**Can the lock-key poll go? (37.03–37.04).**

* The 120 ms lock-key poll is 3 bit reads per tick: negligible CPU, but about 8 wake-ups a second. That stops CPU package C-states and matters slightly on laptops.
* Option: poll only while the lock-key activity is enabled (it already is), and drop to 250 ms on battery.
* Keyboard language: stays as is (already gated).

**Fewer wake-ups (37.05–37.09).**

* Consolidate the 1 s timers that run at the same time (media, timer, levels) onto one shared heartbeat.
* Stop everything that isn't visible — already the policy, keep testing it.

**Display off, sleep, wake (37.10–37.12).**

* On display-off and sleep (`PBT_APMSUSPEND`, `GUID_CONSOLE_DISPLAY_STATE`), pause rendering, live glass and monitors.
* On resume, re-query everything: devices, media session, monitors, DPI. Treat resume as a "soft restart" of the services.

**Storms and duplicates (37.13–37.14).** Debounce bursts (device arrivals, Wi-Fi flaps) with a 200–500 ms settle, which the code already uses. Deduplicate by key plus time window.

**Events vs polling (37.15) [Challenge].** Events are not always cheaper. An event that fires 100 times a second (mouse move, window move) costs more than a 1 s poll, so debounce them, which WinOrbit does.

**Measuring wake-ups (37.16).**

* `powercfg /energy` and `powercfg /sleepstudy` (on laptops).
* A WPR "CPU usage (precise)" trace, opened in WPA, shows context switches per second for WinOrbit.

## 38. Threading and stability

**What a concurrency audit would look at (38.01–38.05, 38.17).**

* Every `async void` (26 of them) — should be `async Task`, except true event handlers, which need try/catch inside.
* Every `.Result` or `.Wait()` on the UI thread — grep for them.
* Every Windows Runtime call made on the UI thread (the media session, notification listener) needs a timeout.
* Every shared field touched from timer threads needs a lock or `Interlocked`.

**Specific race risks (38.06–38.08).**

* **Rapid media changes:** use a version number per media update and drop stale async results. Some code does this.
* **Rapid theme changes:** coalesce to the last change (debounce about 100 ms).
* **Live glass on/off:** the D3D device is created lazily. Guard create and dispose with one lock and an "intended state" flag.

**Resources across threads (38.09–38.11).**

* WPF objects are thread-bound, so freeze brushes and bitmaps (`Freeze()`) before sharing them across threads.
* Wrap native handles in `SafeHandle`.
* COM objects: `Marshal.ReleaseComObject` in `finally`.

**Crash recovery and shutdown (38.12–38.13).**

* Unhandled exceptions are logged. For non-fatal UI exceptions, mark them handled, disable the feature, and show a gentle note.
* At shutdown, cancel all `CancellationTokenSource`s, then dispose services in reverse start order, with a 2 s overall budget.

**Finding hard bugs (38.14–38.16).**

* **Stress tests:** a hidden `--stress` switch that toggles themes, opens and closes the island, and fires fake activities 10,000 times while logging exceptions and handle counts. This is cheap and finds real bugs.
* **[Challenge]** Some past fixes were symptom patches, for example "RenderGuard" falling back to software rendering. Each fallback should log *why* it happened, so the root cause can be found later.

---

## 39. True liquid-glass rendering

**What makes glass "true" (39.01–39.09) [B/C + Measured].** True liquid glass **refracts** the background through a curved rim. Plain transparency and blur only frost it.

* **Rim refraction:** offset the sampled background along the surface normal, by an amount that grows with an edge profile (a "squircle" height map).
* **Chromatic dispersion:** sample R, G and B with slightly different offsets, only at the rim.
* **Highlights:** a specular term on the rim from a fixed light direction.
* **Thickness:** scales the offset.
* **Frosted vs clear:** blur first, then refract.
* **Bright vs dark backgrounds:** adapt the tint to keep text contrast.
* WinOrbit 2.0's **liquid lens** (`LiquidLensEffect`, `LiquidGlassEffect`) implements refraction and rim light in Pixel Shader 3.0 over a captured backdrop.

**Animation, sweeps, shared textures (39.10–39.12).**

* During springs, pass the current size and radius into the shader so the rim follows the shape.
* Light sweeps: animate one shader parameter slowly (≥ 2 s), only while visible, and never under Reduced Motion.
* Several glass elements on one monitor should sample **one** shared captured texture (the backdrop), never capture each.

**Shader model limits (39.13–39.16).**

* PS 3.0 limits instruction counts and blocks multi-pass blur inside the shader, so the blur is done before the shader runs.
* Newer shader models need D3D11 interop: more quality, more complexity.
* **Scaling with hardware:** the `RenderCapability.Tier < 2` or software path uses static blurred glass.

**How close to Apple, and what's next (39.17–39.20) [Challenge].**

* It is **not** equivalent to Apple's. Apple renders glass in the system compositor with the real live background at full rate. WinOrbit samples a capture, so it lags and is lower resolution.
* Physically accurate refraction is **not** needed. Perceptual cues (rim bend, highlight, slight dispersion) are what people notice.
* Biggest perceptual gain for the least cost: a correct **edge highlight plus a slight inner shadow**. These are cheaper than more refraction samples.

## 40. Live glass and desktop capture

**How it works today (40.01–40.04) [Measured: `Services/LiveGlass.cs`, 770 lines].**

* Windows Graphics Capture of the monitor area behind the island.
* Captured on a lazily created D3D11 device, downscaled, and fed to the shader. Up to about 20 captures a second while something under the island changes.
* WinOrbit's own windows are excluded from capture (`WDA_EXCLUDEFROMCAPTURE`), which avoids recursion.
* Alignment uses the window's physical-pixel rectangle on that monitor.

**Window moves, monitor changes, driver resets (40.05–40.09).**

* Capture continues while windows move, minimise or maximise, because it captures the monitor, not windows.
* Monitor disconnect: the capture item closes, so catch it and recreate it for the new monitor.
* Driver reset (`DXGI_ERROR_DEVICE_REMOVED`): dispose the device and recreate it lazily on the next frame.
* Temporary failures: exponential back-off, falling back to static glass after N failures.

**Protected content, video, HDR (40.10–40.12).**

* DRM-protected windows capture as black. That is correct, and must never be bypassed. Fall back to the tint.
* Over video, capture frequency is the cost. Lower it to about 10 a second, or freeze while video plays under it.
* HDR: capture is SDR-tone-mapped or FP16 depending on the format. Check on an HDR screen; until then, document it as "untested on HDR".

**Capture rate and cost (40.13–40.17).**

* Quarter resolution at ≤ 20 a second is a sensible balance. Better: **adaptive**. Use the frame-arrived event's dirty regions; when nothing under the island changed, capture nothing.
* Copy only the sub-rectangle behind the island (`CopySubresourceRegion`), not the full monitor.
* Dispose everything when live glass is off: the device is lazy, so verify it is also *released*.

**Screenshots and privacy (40.18–40.21).**

* Excluding WinOrbit from screenshots surprises people who *want* their island in a screenshot. Add a per-feature "Show in screenshots" switch, like the game bar's `InCaptures`.
* WinOrbit's own screenshot tool can't reproduce live glass exactly, because the backdrop is the screen itself.
* **[Challenge] Is it worth the complexity?** Live glass is the most complex subsystem for one visual effect. Keep it optional and off on battery, and make sure that when it's off it costs nothing.
* **Privacy:** frames stay in GPU memory and are never stored or sent. This is in PRIVACY.md.

## 41. GPU compatibility

**What has actually been tested (41.01–41.04, 41.17) [Measured].** Only on an NVIDIA GTX 1660 SUPER with one 1080p 60 Hz monitor. AMD, Intel iGPUs, hybrid laptops and old GPUs are **untested**.

* Advertising live glass "broadly" is not yet justified. Say "tested on NVIDIA" until beta reports arrive.

**Hybrid laptops (41.05).** D3D11 device creation picks the default adapter, which on Optimus/hybrid laptops is usually the iGPU unless the app is set to "high performance". WinOrbit should **prefer the iGPU** (`DXGI_GPU_PREFERENCE_MINIMUM_POWER`) to avoid waking the dGPU.

**No acceleration, device loss, display changes (41.06–41.10).**

* No hardware acceleration (RDP, VMs, broken drivers): WPF falls back to software. Detect it with `RenderCapability.Tier` and turn off shaders.
* Device loss: see §40.
* Refresh rate and DPI changes: handle `WM_DISPLAYCHANGE` and `WM_DPICHANGED` by re-creating the capture and re-laying out.
* HDR: WPF renders SDR, and Windows maps it. Colours may look washed out with HDR on. Test.

**DWM's share of the cost (41.11–41.12).** Every topmost, translucent, animated window costs the Desktop Window Manager (`dwm.exe`) composition time, so WinOrbit's real GPU cost is partly booked to dwm. Measure dwm's GPU use with and without WinOrbit (Task Manager GPU column, or PresentMon / WPA GPU view).

**GPU memory and latency (41.13–41.14).** Use Task Manager › Details › "Dedicated GPU memory" and "Shared GPU memory" columns for WinOrbit. Measure latency from input to the next present with PresentMon.

**Heavy GPU load (41.15–41.16).** When a game is in the foreground, WinOrbit already hides and pauses the system monitor. Add: if GPU utilisation is above 90 % for 10 s while WinOrbit is visible, drop to static glass.

---

## 42. Checking WinOrbit's performance claims

**What the README says vs what was measured [Measured — this is the most important finding in this part].**

* **The README claims:** *"About 80 MB of RAM in use and under 0.1 % CPU at idle."*
* **Working set (42.01–42.04).** The 18 Nov benchmark measured a 77.5 MB average **working set**, 169–199 MB **private bytes**. On 3 Dec, with your real setup, private bytes were **240–276 MB**.
* **[Challenge] What the numbers mean.**
  * Working set is what is in RAM right now. Windows can trim it.
  * Private bytes is memory the process has committed and nobody else can use.
  * Task Manager's default "Memory" column shows the **private working set**.
  * Competitors are compared on private bytes (memory note, 3 Dec).
* **[Challenge] The working-set trim.** `App.xaml.cs:244–245` forces a full GC and then calls `SetProcessWorkingSetSize(-1,-1)`. That **trims the working set** so the number looks smaller. The pages come straight back on next use (soft page faults), so it makes the README figure look better than the real need (**45.15–45.16**).
  * **Recommendation:** quote private bytes and working set **both**, with the date and setup, and link the raw JSON.
* **CPU (42.02, 42.05–42.06, 42.18).**
  * 0.05–0.08 % of the machine (0.6–0.9 % of one core) over 5 minutes is a real measurement, but of one state: island collapsed, no music, main window closed.
  * "Idle" must be defined, and active states measured too (music playing, live glass on, widgets visible).
  * Low idle CPU does **not** prove low impact. Wake-ups, GPU composition and memory pressure matter too.
* **What the numbers leave out (42.07–42.09).** GPU memory, dwm's extra cost and native allocations (WPF's milcore and the driver) are **not** in the README claim. Private bytes includes native allocations; working set includes them too.
* **Full-load and other scenarios (42.10–42.16).** No measurement yet with every feature on, multiple widgets, live glass, Music Mode or the installed vs portable builds. Start-up 0.63–0.93 s was measured warm. A cold start after reboot is unmeasured.
* **Lighter than rivals? (42.17, 42.19) [Challenge].** WinOrbit is **not** lighter than its competitors on RAM. Nova Island measured ~13 MB vs WinOrbit's ~240 MB private (3 Dec). It may be lighter *per feature*, but that claim needs equal-feature comparisons. **The marketing claim "featherweight" is currently stronger than the evidence.**
* **A reproducible benchmark report (42.20).** It contains:
  * the exact build, hardware, Windows build, display and DPI;
  * the scenario script (`tools/bench.ps1` plus a scenario file);
  * 3 runs, reported as mean ± range;
  * private bytes, working set, CPU % of machine and of one core, wake-ups per second, GPU %, dwm's delta, handles and threads;
  * raw JSON committed;
  * how to rerun it.

## 43. Performance budgets

**Proposed budgets (43.01–43.11) [Inference — targets to adopt; you decide].** Measured on the reference PC, release build. "Active" means music playing, island visible and 3 widgets.

| Metric | Budget |
|---|---|
| Idle private bytes | ≤ 200 MB now → ≤ 150 MB goal |
| Idle working set | ≤ 100 MB |
| Idle CPU | ≤ 0.1 % of the machine; ≤ 2 wake-ups a second (excluding the lock-key poll while enabled) |
| Active CPU | ≤ 1 % of the machine |
| Live glass on | ≤ +1 % CPU, ≤ +3 % GPU |
| Start-up (warm, to island visible) | ≤ 1 s |
| Start-up (cold) | ≤ 3 s |
| Interaction latency (hover/press → first visible change) | ≤ 50 ms |
| Animation | ≥ 95 % of moving frames on time at 60 Hz; first frame ≤ 1 refresh late |
| Installer | ≤ 10 MB |
| Installed | ≤ 40 MB |
| Battery | WinOrbit idle adds ≤ 1 % to a laptop's drain (measure with `powercfg /batteryreport` across two identical 1-hour sessions) |

* **Per feature (43.11):** each optional feature gets "cost when off: 0" plus its own active budget.
* **Laptop vs desktop (43.12):** same budgets, but on battery the visual tier drops automatically.

**Catching regressions (43.13–43.14).**

* A CI job can't measure GPU reliably on GitHub runners, but it **can** catch obvious slowdowns:
  * start-up time of a `--startup` run that is closed after 10 s with `WinOrbit.exe --quit`;
  * private bytes at 10 s;
  * test-suite time.
* Rule: a regression of more than 10 % on the reference PC blocks a release until explained.

**Is RAM worth chasing? (43.15–43.17) [Challenge].** Saving 10 MB of RAM is not worth a worse experience. Users notice **hundreds** of MB in Task Manager, not tens. The meaningful RAM target is the gap between ~240 MB and the ~100–150 MB class. That gap is mostly WPF's render engine plus images, not your code. Spend effort there only with a profiler showing where the bytes go.

## 44. CPU

**Which functions cost the most (44.01–44.07) [Unknown — not yet profiled at function level].** From the 19 Nov measurement, **≈ 75 % of the island's CPU is the render thread during motion**. That makes motion length, not code, the main cost.

Profile with:

* **dotnet-trace** (`dotnet-trace collect -p <pid> --profile cpu-sampling`), then open the `.nettrace` in PerfView or Visual Studio. Claude can read the summary text from PerfView's command-line exports.
* Or **WPR** (`wpr -start CPU -start GPU`), then WPA.

**Cheap wins (44.08–44.12).**

* Cache computed geometry and brushes.
* Coalesce UI updates (one per frame at most).
* Lazy-create panels.
* Adaptive rates (sample the system monitor at 1.5 s only while visible — already done).

**Spikes and per-core load (44.13–44.16) [Challenge].**

* 0.05 % of 12 threads is 0.6 % of one core. Report both numbers.
* Detect spikes by logging any UI-thread operation over 16 ms (a `Stopwatch` around dispatcher frames in debug builds).
* Useful vs wasted work: wasted work is work whose result never reaches the screen (computing hidden panels, updating while collapsed). Profile with the island collapsed and look for any samples.

## 45. Memory

**Where the memory goes (45.01–45.04) [Partly measured].**

* `--memory-report` logs a breakdown.
* The 3 Dec work found:
  * WPF's render engine plus the driver;
  * wallpaper bitmaps (fixed by LOH compaction);
  * the live-glass D3D device (made lazy).
* Images are usually the largest managed cost. Decode at display size (`DecodePixelWidth`) and `Freeze()`.

**Leaks (45.05–45.11).**

* **The big WPF leak sources:**
  * event handlers on long-lived objects (`Hub` events!) from short-lived windows;
  * `DispatcherTimer`s that are never stopped;
  * bitmaps held in static caches.
* **How to test:**
  1. Open and close every window and tab 50 times.
  2. Force GC, take a dump (`dotnet-gcdump collect -p <pid>`).
  3. Compare the type counts between two snapshots.
  4. Growing `IslandWindow`, `Page` or `BitmapImage` counts mean a leak.
* **Caches:** cap them (album art LRU of 20, icons LRU of 200).

**Low-memory conditions (45.12).** Subscribe to memory-pressure notifications, or check `GC.GetGCMemoryInfo`. Under pressure, drop caches and turn off live glass.

**Lazy init and sharing (45.13–45.14).** Lazy initialisation is already the pattern. Widgets share one system-monitor sampler and one palette — keep it that way.

**Forced GC (45.15–45.16) [Challenge].**

* The forced `GC.Collect(2, Forced, blocking, compacting)` plus working-set trim after start-up mostly improves **the number in Task Manager**, not the real requirement.
* It costs a pause and later page faults.
* **Keep only LOH compaction after large wallpaper work, and drop the working-set trim**, or keep it but stop quoting the trimmed figure as typical.
* Measure both ways and decide on data.

**Soak tests (45.17).** Run 24 h, 72 h and 7 days with a playlist and periodic activities, sampling every 5 minutes. A flat trend means pass. Use `tools/bench.ps1 -Seconds 86400 -Interval 300`.

## 46. Start-up, battery, gaming

**Start-up (46.01–46.06).**

* Start-up is measured at 0.63–0.93 s warm.
* **Must start immediately:** the island and the hotkeys. **Everything else** can wait 2–5 s after the island is visible: widgets, launcher index, Rainmeter, update check.
* A login delay isn't needed while start-up stays under about 1 s, but WinOrbit should run at below-normal priority during the first 30 s after login so it doesn't slow Windows.
* ReadyToRun plus the multicore JIT profile (`startup.jitprofile`) are already used.

**Battery (46.07–46.10).**

* **Unmeasured** — there is no laptop.
* Detect battery saver (`PowerManager.EnergySaverStatus`, already used for the Energy Saver tile). On battery: Reduced Motion-lite, no live glass, slower monitors. On by default, with an option to keep full effects.

**Gaming (46.11–46.18).**

* WinOrbit hides during fullscreen games (`ForegroundWatcher`) and pauses work unless the game bar is shown. Impact on average FPS and 1 % lows is **unmeasured**.
* **Methodology (46.20)** — one game with a built-in benchmark:
  1. Run the benchmark 3× with WinOrbit off.
  2. Run it 3× with WinOrbit on (defaults).
  3. Run it 3× with the game bar on.
  4. Compare average FPS and 1 % lows (PresentMon CSV).

  It passes if the difference is within run-to-run noise (usually ±2 %).
* **Input latency:** a topmost layered window doesn't add input latency to a game in true fullscreen. In borderless mode, DWM composes it — measure it.
* **Exclusive vs borderless:** exclusive fullscreen hides all overlays (the game bar can't show there; documented). Borderless works.
* **Detection:** fullscreen detection compares the foreground window rect to the monitor. It misses "almost fullscreen" windowed games. Allow a per-app "treat as game" list.
* **Overlays:** Xbox Game Bar, NVIDIA and Steam overlays don't conflict; they are in-game hooks, and WinOrbit's bar is a separate window.
* **Coming back after a game:** restore within 1 s of the game losing foreground (debounced, so alt-tab doesn't thrash).
* **Advertising "no gaming impact" (46.19) [Challenge].** Do not advertise it until the test above has been run.

## 47. Comparing with Lite Wallpaper and other light apps

* **Lite Wallpaper's numbers (47.01–47.05) [D — unverified].** Its figures come from its own marketing. Its lightness comes from:
  * a narrow scope (it shows a wallpaper and pauses);
  * native code (Rust);
  * **aggressive pausing** — it stops decoding and rendering when covered, maximised, on battery, or when another app is fullscreen.

  Most of the gain is scope and pausing, not the language.
* **What WinOrbit can copy (47.06–47.07, 47.11).**
  * Pause everything not visible (already the rule).
  * Release, don't just pause: free GPU resources when hidden for more than 30 s.
  * Prefer the iGPU.
  * Coalesce timers.

  None of these needs a new language.
* **Is the comparison fair? (47.08–47.09) [Challenge].** Comparing a wallpaper player to a suite is unfair. Compare WinOrbit's island-only mode with island apps instead. A "0 % CPU" display means "below the display resolution", not "no work".
* **Fair test conditions (47.10).** Same PC, same wallpaper (static), same resolution and DPI, fresh boot, 10 min settle, then 5 min measurement. Same Windows build.
* **Techniques that don't transfer (47.12).** Running wallpaper-only is incompatible with WinOrbit's island, which must stay responsive.
