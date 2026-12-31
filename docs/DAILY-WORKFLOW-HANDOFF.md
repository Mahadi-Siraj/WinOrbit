# WinOrbit daily workflow handoff

> **History.** This describes one round of work from December 2026 on the `feat/first-light` branch. That work was reviewed, corrected and shipped in 3.0. Versions, test counts and next steps below are from that time; for today see the [roadmap](ROADMAP.md) and the [developer guide](DEVELOPER-GUIDE.md).

Branch [feat/first-light](https://github.com/Mahadi-Siraj/WinOrbit/tree/feat/first-light) · baseline `afe612d` · application revision `a9ba352` · Windows x64 · unsigned development build. Version stays 2.0.0. No release, new dependency, settings migration or default network permission change.

## Try it in two minutes

1. Exit the tray app. Extract the portable build to a new writable directory with `portable.flag` beside `WinOrbit.exe`. This isolates app data. Windows integrations and Credential Manager still belong to the Windows account.
2. Show a Tasks widget. Turn on Dynamic Island → Screen glow → Tasks and AI. Press Alt+Space, type `/task add Buy coffee` and choose the list. Open the launcher again and press Enter on `/task coffee`. When it was the last open item, look for a green spring and the count. Try `/task done coffee` to reopen it. The island's existing motion and suppression rules apply.
3. Remove an item or clear completed items in the widget. Undo once to put them back. The next removal replaces the undo snapshot. Closing or rebuilding the widget ends the undo window.
4. Put a test file on File shelf. Type `shelf` plus words from the filename, then press Enter to select it in Explorer. The shelf keeps the item.

## Implementation map

### e1ee74b · Tasks and completion feedback

- `Launcher/TaskCommand.cs` reserves the exact slash command, so ordinary searches like “task manager” still work. Up to eight rows are shown. `/task` lists open items. Use `/task open done` to find an open task containing the word “done”. Commands stay local and out of launcher usage history.
- `Services/TaskLists.cs` shares visibility, duplicate ID filtering, stale selection guards, persistence and final-item detection between the launcher and widget. A delete alone cannot finish a list. Reopening and finishing again is a new transition.
- `Widgets/WidgetCore.cs` and `Widgets/Widgets.cs` refresh the affected view without replacing the entry box. Undo keeps the source list and original indexes in memory. It cannot insert deleted items into another list after a restore. The checkbox and delete control support keyboard use.
- `IslandFeedback.ListFinished` reuses the existing feedback path. No new polling loop. For the earlier glow work see [spring motion](SPRING-GLOW-HANDOFF.md) and [launcher previews](LAUNCHER-AND-RECOVERY.md).

### 23319d4 · File shelf

- Adapted the earlier shelf search from `5d8971d` to the current shelf model. `Launcher/ShelfSearch.cs` looks at file and directory names from `Hub.Shelf.FilePaths` in shelf order. It excludes text and links. Typing performs no filesystem checks.
- Selection rechecks island and shelf visibility, membership, path and existence before invoking Explorer. An unavailable network share may still delay the existence check on selection.

### 58f0b48 · Weather

- Adapted weather session handling from `e9ae422`. In `Services/Network.cs`, the ordinary GET gate supports cancellation and rejects results from a revoked session, even after quick re-enabling. AI uses separate clients and keeps its existing loopback rules.
- The widget, island and rain alerts reuse a pending forecast. Successful reports are cached for 30 minutes. Manual refresh joins a pending request. City, units, consent changes and settings reload invalidate the session. A late response cannot overwrite a newer forecast.
- `Shell/Pages/AppPages.cs` cancels a place search when superseded or when leaving Settings. The island and widget subscribe only during their active lifetime. `Services/RainAlerts.cs` stops the delayed first check and guards against alerts from a previous enable cycle.

### a9ba352 · Music and privacy

- Adapted `2423773` for the current Music view, including plain lyrics. All live views use the same recording identity from title, artist, album and rounded duration. Lookup and cache mutation assume the WPF UI dispatcher. Keep that assumption explicit if moving media callbacks to worker threads.
- Track changes cancel obsolete work. Per-view versions reject late completions, including A → B → A. Closing the last live view stops pending work. The built-in sample player uses its own lyrics. Disabling either lyrics or network access clears both caches and refreshes visible words. Cancellation cannot retract data already sent to a provider.
- The timestamp parser skips malformed or out-of-range tags while preserving subsequent valid lines. Missing album or duration metadata can still make similar recordings ambiguous.

## Verification and next Windows session

[Windows CI for a9ba352](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/51005726243) built Release with zero warnings. All 1,022 tests passed, zero skipped. The previous baseline had 997. The 25 additional cases cover tasks (8), shelf (9), weather (3) and lyrics (5). Network tests use in-memory HTTP handlers, including delayed replies after cancellation. No live provider or personal media account is required for them.

Reproduce from the repository root on Windows with .NET 10.

```powershell
dotnet build WinOrbit.sln -c Release
dotnet test tests/WinOrbit.Tests -c Release --no-build
```

The Linux workspace can cross-publish Windows x64. The next acceptance step needs a Windows desktop. CI did not establish the appearance, timing or real device behavior. Use a disposable profile and sample files. Follow AGENTS.md for backup and restore before touching existing app data.

- [ ] Check all four glow origins, 100% and 150% scaling, multiple monitors, Reduced Motion and quiet states. Use launcher previews such as `glow music left` and `glow full top` without changing real connectivity.
- [ ] Test two lists with identical titles. Type a draft in one widget, finish another item from the launcher, and verify the draft and keyboard focus. Confirm one completion cue, no cue on deletion and correct batch undo order.
- [ ] Check Explorer selection with spaces and non-Latin filenames. Remove the shelf entry with the result still open and verify the stale action is harmless.
- [ ] With explicit weather opt-in, switch cities and units while a forecast loads. Confirm one current report across both views. Disable access and check both views clear. Navigate away during a city search and check that no picker appears.
- [ ] With explicit lyrics opt-in, open Music view plus two islands. Switch rapidly between two recordings and back. Verify synchronized text, plain fallback, cancellation and opt-out in the privacy ledger. Compare against player metadata before diagnosing a provider mismatch.
