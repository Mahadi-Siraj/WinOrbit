# WinOrbit launcher previews, recovery and monitoring

> **History.** This describes one round of work from December 2026 on the `feat/first-light` branch. That work was reviewed, corrected and shipped in 3.0. Versions, test counts and next steps below are from that time; for today see the [roadmap](ROADMAP.md) and the [developer guide](DEVELOPER-GUIDE.md).

## Where to pick up

Work continues on [feat/first-light](https://github.com/Mahadi-Siraj/WinOrbit/tree/feat/first-light) after the [spring motion pass](SPRING-GLOW-HANDOFF.md). [Review this round](https://github.com/Mahadi-Siraj/WinOrbit/compare/270c501...57642e4). The app and tests for the portable build are at `57642e4`. The earlier `fix/consent-and-recovery` work informed the changes in `5bab353`. I adapted specific changes from `75e3c60` and `bc2ae76` for the newer island controls. The branches remain separate. No merge, release or version bump was made.

## Try the visible changes

Open the launcher using Alt+Space or the configured shortcut. Type **glow music left** and press Enter. The glow starts on the left for this preview only. Try **glow full top**, **glow low battery right** and **glow**. The last one previews charging from the saved edge. Automatic glow can stay off. The island must be visible. Quiet, capture, high contrast, lock and fullscreen suppression still apply. Reduced Motion keeps the light still. A music preview can use the current cover colour without starting playback.

Clipboard queries using **clip** or **clipboard** now return local history results only. A query with no match stays local. The launcher clears the clipboard query on dismissal. Toggling a profile, including an automatic switch or Restore previous, preserves device-local permissions. Backup restore now checks files first, creates a recovery ZIP, then applies the replacements.

## Code changes

### 5bab353 · Access and backup handling

- `Services/Profiles.cs` applies the desktop layout through `ForDesktop`. The current installation retains clipboard history, app cards and activities, coding agents, AI usage, notifications and notification text, Send to, downloads and screenshot monitoring settings. Old profiles cannot change those choices. Capture uses defaults for these fields in newly saved profiles.
- `Launcher/LauncherIndex.cs` short-circuits clipboard queries before normal web and app matches. Clipboard actions are excluded from usage counts. The launcher and island drop stale results when the clipboard changes. Copy, remove and pin require an item from the current history. Missing files produce failure feedback. Folder paths are accepted. Reset and restore invalidate queued reads, discard unpinned items and reload current pins.
- `Core/DataBackup.cs` limits portable entries to settings, user data and JSON in theme, profile and desktop-set folders. It stages matching entries under a unique directory, rejects duplicate paths and unreadable settings or data, skips and names unreadable themes, profiles and sets, saves a before-restore ZIP, and records each completed move for reverse-order rollback. Unsupported entries are ignored. `KeepAccess` brings back content (automation rules, weather place, AI service and model, capture choices) and keeps this PC's access: network and privacy switches, whether automation and AI chat are on, live glass, wallpaper capture, the Rainmeter program and the island access choices. AI chat turns off when its destination changes. The archive can still contain personal data such as saved pins, notes and custom greetings. Treat it as private.
- `Core/Store.cs` returns write success and leaves failed writes dirty. Backup operations check `TryFlush` first. `Shell/Pages/AppPages.cs` coordinates the UI and reload. The rollback covers failed file swaps. It does not make a multi-file restore atomic across power loss or guarantee that all semantically invalid JSON values are detected.

### 9a1934a · Monitor lifetime

- `Services/SystemServices.cs` skips overlapping ticks. Shutdown stops new work and defers releasing counters until an in-progress read returns. Repeated disposal is safe. Queued callbacks check the current sample, timer and subscribers on the dispatcher. An obsolete sample can be dropped if the UI falls behind.
- GPU initialization can proceed if the Windows performance query is unavailable. Successful NVIDIA library initialization is balanced even if no handle was found. Both valid PDH statuses are accepted. Missing disk idle data now falls back to zero activity instead of a false 100% reading.

### 2f05dee · Launcher preview

- `Launcher/GlowCommand.cs` shares its nine labels with `Shell/Pages/FeedbackSection.cs`. Exact labels and short aliases are accepted with an optional final edge. The override is passed directly into `IslandFeedback.Pulse` for one call. It never writes to preferences. Unrecognised commands continue through normal launcher search.

### 57642e4 · Reset and restore edge cases

- A reset first saves pending data and checks the settings write before closing the current session. New tests cover case-insensitive duplicate entries and explicit nulls in required settings or data fields.

## Verification

**[Final Windows CI](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/51003383833) passed all 997 tests on 57642e4. Zero tests were skipped. The build reported zero warnings and zero errors.**

The previous round ended at 970 Windows tests. The [first Windows run](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/51002853167) passed 982 tests, including the clipboard test that could not load Windows desktop components on Linux. A subsequent local Release build passed with zero warnings, and 23 portable tests passed before the last three restore cases were added.

Run the following on Windows with .NET 10 from the repository root.

```powershell
dotnet build WinOrbit.sln -c Release
dotnet test tests/WinOrbit.Tests -c Release --no-build
```

### Remaining physical checks

Use a fresh portable folder with synthetic data. Verify that a preview from each edge leaves the saved direction unchanged. Check keyboard focus after the launcher closes. Switch profiles with clipboard history off and then on. Confirm that the access choice survives both directions. Restore a test ZIP with conflicting access settings, check pinned text, and verify the recovery ZIP. Simulate a busy monitor while hiding widgets and quitting. The automated tests use temporary files and simulated slow readers. No personal backup was restored or real hardware toggled. The unsigned x64 executable was cross-published from Linux as a self-contained single file with ReadyToRun disabled and still reports 2.0.0.
