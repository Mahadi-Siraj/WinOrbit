# WinOrbit engineering health and continuation notes

> **History.** This describes one round of work from December 2026 on the `feat/first-light` branch. That work was reviewed, corrected and shipped in 3.0. Versions, test counts and next steps below are from that time; for today see the [roadmap](ROADMAP.md) and the [developer guide](DEVELOPER-GUIDE.md).

**8.8/10**, up from **7.8/10** on the same five equally weighted criteria. The largest practical gains are safer recovery, preserving edits across fast switches and moving recent-file lookup off the launcher's input thread. The [Windows Release run](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/51107895594) passed **1,090 tests**, with zero skipped, zero failed, zero build warnings and zero errors.

| Reference | Value |
|---|---|
| Working branch | [Mahadi-Siraj/WinOrbit • feat/first-light](https://github.com/Mahadi-Siraj/WinOrbit/tree/feat/first-light) |
| Previous assessment | [Spatial handoff](SPATIAL-HANDOFF.md) at `3c84a20`, with 1,034 Windows tests passing |
| Tested application and tests | [28ad69437931b44fed5afd0c6d644fc3a1ecce95](https://github.com/Mahadi-Siraj/WinOrbit/commit/28ad69437931b44fed5afd0c6d644fc3a1ecce95) |
| Change review | [Compare the application revisions](https://github.com/Mahadi-Siraj/WinOrbit/compare/3c84a20...28ad694) |
| Distribution | Unsigned self-contained development build for Windows x64. Version remains 2.0.0. No merge or release. |
| Scope | WPF on .NET 10. No new runtime packages, permissions, network features or persisted schema changes. |

After the tested revision, the user guide, privacy audit, developer guide and this report were updated. Before continuing, run `git status -sb` and `git diff 28ad694 HEAD -- src tests` to identify any newer work.

## How the score was calculated

This is an engineering review judgment. A passing test count cannot establish coverage, visual quality or hardware performance. Each area counts for one fifth of the total.

| Area | Previous | Now | Why it moved and what still limits it |
|---|---:|---:|---|
| Build and regression safety | 9 | 9.5 | 56 additional passing cases. Windows exercises WPF, compatibility fixtures and failure paths. Physical devices, installer upgrades and real system recovery remain separate checks. |
| Structure and reuse | 8 | 9 | Widget families and island responsibilities now have separate files. One store coordinates pending edits. Shared helpers cover clipboard retries, search announcements and WPF tests. The island partials still share state. |
| Responsiveness | 8 | 9 | Independent background shell indexes, measured scoring gains, a bounded image cache and fewer waits on the dispatcher. Real launcher latency, GPU frame gaps and idle power still need measurement. |
| Accessibility and visual QA | 7 | 8 | Keyboard search can put focus on a named control. Automated tests check its WPF peer, help text, value and eligibility. Screen reader behavior, focus visibility and mixed-DPI layouts need a live pass. |
| Maintainability and diagnostics | 7 | 8.5 | Explicit file errors, retryable writes, recoverable partial restores and independent cleanup paths reduce silent failures. Some large files, global services and broad catches remain. |
| **Mean** | **7.8** | **8.8** | **44 points across five categories.** |

## What changed and why

### Windows settings recovery • `4dc2036`

`WindowsIntegration/WindowsRecovery.cs` owns the recovery record used by Windows Tweaks, quick appearance changes and wallpaper changes. The normal app and the early command-line revert path take the same exclusive file lock during changes. For a batch, the app collects missing originals, validates them and saves the batch before writing any new Windows value. A later edit keeps the original already recorded. A damaged record stops the action. Changing the system theme no longer implicitly toggles the taskbar accent.

Restoration attempts each recorded value. Success removes that entry from the pending record. Unavailable settings, failures and a wallpaper on an unplugged drive remain available for retry. A wallpaper file that was deleted is reported once and dropped, so a new original can be recorded. A fully restored record is archived. The UI reports outstanding work and `--revert-tweaks` returns a failure exit code for an incomplete restore. A disk failure while saving partial progress may leave the prior record intact, so a retry can repeat an already successful operation.

`WindowsRecoveryTests.cs` uses fake settings and temporary files to exercise blocked saves, failed original reads, malformed records, retries, missing settings and archive timing. No live registry changes or radio toggles were used for this verification. These records capture the supported values WinOrbit understands. They do not preserve every registry key or distinguish every absent value from its default.

### Theme edits, settings and transfers • `c275db9` and `51b5dac`

The former theme timer consulted the current theme after 700 ms. A switch during that interval could save a different theme and lose the last slider edit. `Design/ThemeEngine.cs` now updates the gallery immediately and gives `Core/Store.cs` a snapshot keyed by theme ID. The shared 600 ms timer coalesces repeated edits. A flush saves pending themes before recording a new active theme ID. Failed entries remain eligible for retry, while independent notes and tasks can save. Explicit deletion cancels the pending write after successful removal.

Backup, restore, reset, restart and normal quit now account for pending themes. A failed restart save keeps the existing session. Quit offers **Stay open** as the default if flushing fails. This protects orderly exits. A process kill can still lose edits waiting for the debounce interval.

`Core/Json.cs` separates local recovery from imports. Local reads reject missing required objects and null entries inside stored lists or dictionaries. A readable previous save can repair a damaged primary on the next flush without rotating the damaged file over the good copy. The reader attempts to retain the damaged file as `.corrupt`. Import reads only the chosen file. ZIP staging uses the same validation before replacement. Temporary writes use unique names and are cleaned up on failure.

Explicit theme, profile and set writes must succeed before the corresponding in-memory collection is changed. Profile rename and update preserve the previous object on failure. Reloading a profile list avoids duplicate automation handlers. A shared theme can still remain as a separate imported item if a later write for its containing profile or set fails. Multi-file import is a useful follow-up for transactional cleanup.

See `SaveReliabilityTests.cs`, `DataBackupTests.cs`, the existing 1.3.2 fixture tests in `CoreTests.cs` and the shared STA runner in `WpfTest.cs`.

### Launcher and settings search • `fcb2491` and `a6b5064`

`Launcher/LauncherCatalog.cs` keeps independent STA workers for installed applications and recent shortcuts. Each source permits one outstanding refresh and publishes a complete snapshot. A failed refresh leaves the prior snapshot available. Refreshes are demand-driven, with a five-minute interval for applications and 15 seconds for recent files. Opening the launcher previously resolved up to 60 shortcuts on the UI thread. A blocked shell call can still occupy its own worker. Closing the launcher cancels that session's wait.

`LauncherIndex.Match` now scans spans for words, initials and keywords. The comparisons use ordinal case-insensitive matching. Settings search precomputes keywords and creates hit objects only for matching entries. Shell results arriving late leave a manually navigated list, a pending confirmation and local clipboard, task or shelf commands alone.

`Design/SearchFeedback.cs` sends Windows automation notifications when a listener exists. The launcher announces position and confirmation. For clipboard, task, shelf, recent-file and web rows the extra announcement uses a category. Visible controls remain readable through normal UI automation. Settings search uses Enter to focus the first eligible control within the chosen row or section. Escape returns to the selected dock item. Navigation guards prevent a delayed reveal from acting on a replacement page.

`Shell/Pages/PageKit.cs` isolates subscription cleanup failures so later releases still run. See `LauncherHealthTests.cs` and `SpatialSurfaceTests.cs` for scoring, cache refresh, keyboard, automation and lifecycle checks.

### Capture and image memory • `38d313c` and `28ad694`

`Capture/CaptureJobs.cs` tracks photo saves and recording starts and stops. Quit rejects new capture work and waits for outstanding operations, including a stop that already cleared the active recorder. It checks once more for a recording that finished starting during shutdown. The overall wait is bounded at 25 seconds. A stalled encoder or forced shutdown can still leave an incomplete video.

The PNG path publishes a completed temporary file without replacing another process's file. Filename exhaustion returns an error. A failed video start cleans up only when the recorder acquired an output stream. A cancelled transcode cannot report a saved video. Capture objects and audio resources are released independently. The sound worker now signals completion instead of blocking the dispatcher with a thread join.

The island reports the actual clipboard and disk outcomes. Screenshot and OCR clipboard retries yield to input and the OCR path stops retrying when its overlay closes. `Launcher/ShellImageCache.cs` limits decoded 32-bit pixels to 16 MiB and entries to 400, evicts least recently used items and retries missing images after 30 seconds. This budget excludes WPF overhead and images still referenced by visible controls. Shell image extraction still happens synchronously on cache misses.

`CaptureReliabilityTests.cs` uses synthetic tasks, temporary files and clipboard callbacks. `ShellImageCacheTests.cs` uses in-memory WPF bitmaps. Neither test suite records the desktop or tests a real encoder.

### Code organization • `ff237e8`

The former 1,548-line `Widgets/Widgets.cs` is now a catalog plus seven implementation files. `ClockWidget.cs` is the largest at 433 lines. The 1,397-line `IslandWindow.xaml.cs` is now 707 lines. Its motion, pointer handling and navigation live in `IslandWindow.Motion.cs`, `IslandWindow.Pointer.cs` and `IslandWindow.Navigation.cs`. The moved class bodies and sections were compared with `38d313c` after unused imports were removed. They matched. The [developer guide](DEVELOPER-GUIDE.md) maps the new paths.

## Verification evidence

| Windows CI | Revision | Passed | Main addition |
|---|---|---:|---|
| [Previous run](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/51094928336) | `e7aafb0` | 1,034 | Prior baseline |
| [Recovery](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/51103274929) | `4dc2036` | Passed | Windows recovery. The job status is verified but its count was unavailable when writing this report. |
| [Save queue](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/51104663403) | `c275db9` | 1,049 | Theme switching and blocked writes |
| [Launcher](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/51105493109) | `fcb2491` | 1,065 | Scoring and worker behavior |
| [Capture](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/51106155624) | `38d313c` | 1,073 | Capture completion and file ownership |
| [Storage](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/51106767608) | `51b5dac` | 1,081 | File split, imports and nested validation |
| [Keyboard](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/51107350354) | `a6b5064` | 1,086 | WPF focus, privacy and page cleanup |
| [Final code](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/51107895594) | `28ad694` | 1,090 | Cache eviction and clipboard retry |

The Linux workspace also cross-built the Release solution with warnings treated as errors and published a self-contained x64 Windows executable using SDK 10.0.405. The Windows test job is the runtime verification. The packaged executable has SHA-256 `c0050ec1c1cc1c6d2336070f474e35607ad713e1f3d42436b528aca1fe6a772f`.

### Launcher scoring measurement

Both scoring implementations were extracted from the committed `LauncherIndex.cs` versions at `3c84a20` and `28ad694` and verified against Git. The separate benchmark ZIP includes those methods, a .NET 10 console harness, the synthetic corpus and raw outputs. Run `dotnet run -c Release --disable-build-servers` inside the extracted folder with `DOTNET_TieredCompilation=0`.

Each run evaluates 16 titles against 16 queries, with 50 warmup rounds and five measured rounds of 1,000 passes per implementation. The table shows median wall time per 256,000 calls on the Linux worker. Both runs found zero differing scores on the 256 sample combinations. The allocation figures use `GC.GetAllocatedBytesForCurrentThread` around the scoring loop.

| Measurement | Previous | Current |
|---|---:|---:|
| First run median | 171.82 ms | 38.09 ms |
| Repeat median | 156.46 ms | 36.99 ms |
| Managed allocation per measured round | 186,848,000 bytes | 0 bytes |

This covers the matching function. It excludes shell enumeration, icon extraction, sorting and UI layout. The sample cannot establish equivalence for every language or input. The Windows suite also checks a 1,000-candidate allocation budget.

### Static scan

Counted tracked `.cs` and `.xaml` files below `src/WinOrbit` at both revisions. The counts include blank lines and comments. Empty catches match `\bcatch\s*(?:\([^)]*\))?\s*\{\s*\}`. An empty cancellation handler or best-effort shutdown path can be intentional. The counts identify review work and do not measure defect density.

| Signal | Previous | Current |
|---|---:|---:|
| Application files | 140 | 157 |
| Lines | 41,334 | 42,042 |
| Largest application file | 1,548 | 1,030 |
| Empty catch bodies | 78 | 62 |
| `async void` methods | 25 | 22 |
| Explicit `Thread.Sleep` calls | 6 | 4 |
| Rendering subscriptions / unsubscriptions | 5 / 5 | 5 / 5 |
| Forever repeat declarations | 4 | 4 |

The increase in source lines includes explicit failure handling, new helpers and separate files. Matching rendering counts cannot establish that each subscription ends on every execution path.

## Reproduction and next checks

Use a Windows machine with .NET 10 for WPF execution. In an existing checkout with no conflicting local edits, run

```powershell
git fetch origin
git switch feat/first-light
git pull --ff-only origin feat/first-light
dotnet build WinOrbit.sln -c Release -warnaserror
dotnet test tests/WinOrbit.Tests -c Release --no-build
git diff --check 3c84a20..HEAD
```

The portable ZIP includes `portable.flag`. Close other instances and extract the entire ZIP into a clean writable folder before launching. The Data directory is local to the copy. Windows appearance settings, startup integration and Credential Manager still belong to the current account. Keep real user data backed up as directed in AGENTS.md.

1. **Measure real input and rendering.** Use the same Windows PC for the baseline and current builds. Compare cold and warm Alt+Space, a slow recent target, keyboard input while results arrive, idle CPU, private bytes, mixed-DPI motion and p95 frame gaps with `tools/bench.ps1` and `WINORBIT_FRAMES=1`. Include software rendering and media playback. Synchronous shell icon cache misses and first-time settings indexing are the next profiling targets.
2. **Verify accessibility on a real desktop.** With Narrator, check Ctrl+K, Escape, Enter into a switch or slider, private result wording and second-Enter confirmation. Try the minimum window, 100%, 150% and mixed DPI, high contrast, reduced motion and all four island edges. Use demo events, keeping real devices untouched.
3. **Exercise recovery safely.** Use disposable settings and a temporary writable folder. Adjust two themes, switch immediately, export and reopen. Deny writes in the test folder, choose Stay open, repair access and retry. Exercise live Windows changes only with explicit approval on a disposable account or VM.
4. **Verify capture hardware.** With consent and a non-sensitive test scene, test clipboard contention, silent and system-audio recordings, Stop immediately followed by Quit, countdown cancellation and a playable final MP4. Check that audio and GPU resources settle after repeated sessions.

The remaining evidence depends on an interactive Windows desktop, real audio and graphics devices, or an approved disposable account. No manual pass, hardware trace, code signing, exhaustive bug removal or public release is claimed here.
