# WinOrbit continuation handoff

**Ready for native Windows testing.** This pass covers work after `d320eea`. The [first report](IMPLEMENTATION-HANDOFF.md) explains the earlier clipboard, recovery, backup, file shelf, island and music work. Its build references and totals describe that earlier snapshot.

The repository is [Mahadi-Siraj/WinOrbit](https://github.com/Mahadi-Siraj/WinOrbit). The local branch `fix/consent-and-recovery` starts at `75eb851`. The app source in the refreshed x64 preview is `d991c0b`. The study and regression tests bring the reviewed revision to `e80453f`. There are no changes to app source after the build revision. The next commit adds this handoff. Nothing was pushed, signed or released. Keep the version at 2.0.0 until the owner decides to release.

## What changed and why

| Commit | Problem | Outcome |
|---|---|---|
| `2423773` | A late lyrics response could belong to another recording. Multiple islands could start identical requests. | Islands share a lookup keyed by trimmed title, artist, album and rounded seconds. Track changes cancel obsolete work. Each display rejects obsolete responses. Revoking access clears the cache. Invalid timestamps are skipped without losing subsequent valid lines. |
| `e9ae422` | Weather results could outlive their city, units or permission. | Concurrent consumers share the pending forecast. Changing settings cancels obsolete searches and forecasts and refreshes an open island page. The network gate rejects earlier responses even across a quick off/on cycle. Rain alerts check their current session before showing a card. |
| `5d8971d` | Shelf retrieval required returning to the island. | With the island and shelf enabled, Alt+Space → `shelf` lists session items. `shelf march invoice` matches every word in the name. Parent folders distinguish duplicates. Enter requests Explorer selection, even for programs. |
| `d991c0b` | Enabling update checks while internet was paused could reactivate lyrics and weather. | The master switch resumes previous choices. Enabling a single feature from a shortcut while paused switches off other paused features. The selected city is retained. Existing choices remain intact if internet access was already on. |
| `5c67a44` | Repeated redraws and keyboard focus changes disrupted the study. | Redraw only when a waveform bar changes, update the clock once per second and avoid repeating the current phrase for screen readers. Escape returns focus only when the menu was open. The page follows changes to system reduced motion. The test and one-file export share the same generator. |
| `e80453f` | A pure matcher test could miss a launcher fallback or a usage write. | The integration test exercises actual routing, two files with identical names, disabled states, unmatched queries and the usage counter. It restores the prior process-wide store after running. |

## Implementation details for the next agent

* Start in `src/WinOrbit/Services/Network.cs`. The UI dispatcher owns the shared tasks. Cancellation is cooperative. The response checks protect against a transport completing after cancellation. Revocation cannot retract data already sent. The gate records cancellation in the in-memory ledger. No new destination or app dependency was added.
* Keep the master switch and shortcut behavior separate in `Core/Models.cs`, `Services/Updates.cs`, and `Shell/Pages/Welcome.cs`. Changes to online settings should also invalidate relevant consumers in `Shell/Pages/AppPages.cs`. The new tests use synthetic responses and never need a real city or song.
* `Hub.Shelf` is the single in-memory collection for every island and the launcher. `Launcher/ShelfSearch.cs` matches only the whole prefix. Its local hint prevents a web fallback when disabled, empty or unmatched. The launcher clears the private query when dismissed, omits these results from usage counts and avoids logging titles on private action failures. Only selecting a result checks the file system. A disconnected network share may delay that check on the UI thread. Measure on Windows before changing the interaction.
* The standalone study is still an experiment. The audio is an original instrumental and the phrases are sample text. Playback checks provide no evidence of reader preference. Run the reader comparison in the [study instructions](../experiments/music-mode/README.md) before considering WPF integration.

## Verification

| Check | Result |
|---|---|
| .NET 10 Release build | Successful with zero warnings and errors. The final test-only change was recompiled against the same app assembly. |
| Focused selection | 102 passed, 0 failed. |
| Wider selection including the focused checks | 206 passed, 7 failed, 213 total. The failing names exactly match the earlier baseline comparison. |
| Chromium offline study | Passed across six viewport sizes from 320 to 1360 pixels wide in English, Arabic and Bengali. Checked playback, seeking, repetition, loop, free reading, Escape focus, live motion changes and zero observed DOM mutations or waveform clears across 100 renders inside one unchanged bar. No HTTP requests observed. |
| Native Windows suite, installer, Explorer and desktop behavior | Pending. Linux can cross-compile the app and exercise selected managed logic. It cannot verify WPF, WinRT, Windows device behavior or the installer. |

The seven failures cover card icons, timer and reminder cards, three simple-settings/first-run checks and the Windows time-zone table. See the [original failure breakdown](IMPLEMENTATION-HANDOFF.md#verification-record). No expectations were relaxed. No live lyrics, quick-control or Rainmeter tests were enabled.

### Reproduction

The following shell commands reproduce the selections on the prepared Linux workspace with .NET 10.0.405 and managed WindowsDesktop assemblies. The runtime workaround is specific to this host.

```bash
export PATH=/workspace/dotnet:$PATH
dotnet build WinOrbit.sln -c Release -p:EnableWindowsTargeting=true -m:1 --disable-build-servers
focus='FullyQualifiedName~DataBackupTests|FullyQualifiedName~Backups_never|FullyQualifiedName~TweakRecoveryTests|FullyQualifiedName~SettingsTests|FullyQualifiedName~ClipboardConsentTests|FullyQualifiedName~Clipboard_search|FullyQualifiedName~Clip_prefix|FullyQualifiedName~FileShelfTests|FullyQualifiedName~IslandTargetTests|FullyQualifiedName~LyricsSessionTests|FullyQualifiedName~Lyrics_|FullyQualifiedName~Lrc_|FullyQualifiedName~Lyric_index|FullyQualifiedName~Enhanced_lrc|FullyQualifiedName~WeatherSessionTests|FullyQualifiedName~Weather_parser|FullyQualifiedName~Rain_alert|FullyQualifiedName~Network_gate|FullyQualifiedName~ShelfSearchTests|FullyQualifiedName~NetworkConsentTests|FullyQualifiedName~AutomaticUpdateTests'
broad='FullyQualifiedName~DataBackupTests|FullyQualifiedName~Backups_never|FullyQualifiedName~TweakRecoveryTests|FullyQualifiedName~SettingsTests|FullyQualifiedName~ClipboardConsentTests|FullyQualifiedName~Clipboard_search|FullyQualifiedName~Clip_prefix|FullyQualifiedName~FileShelfTests|FullyQualifiedName~IslandTargetTests|FullyQualifiedName~.IcsImportTests.|FullyQualifiedName~.JitProfileTests.|FullyQualifiedName~.LauncherTimerTests.|FullyQualifiedName~.LauncherReminderTests.|FullyQualifiedName~.LauncherWorldTimeTests.|FullyQualifiedName~.ProfileBrightnessTests.|FullyQualifiedName~.IslandPipeTests.|FullyQualifiedName~.QuickControlTests.|FullyQualifiedName~.AutomaticUpdateTests.|FullyQualifiedName~.FeedbackLinkTests.|FullyQualifiedName~.SimpleSettingsAndLiquidToggleTests.|FullyQualifiedName~.PrivacyTests.|FullyQualifiedName~LyricsSessionTests|FullyQualifiedName~Lyrics_|FullyQualifiedName~Lrc_|FullyQualifiedName~Lyric_index|FullyQualifiedName~Enhanced_lrc|FullyQualifiedName~WeatherSessionTests|FullyQualifiedName~Weather_parser|FullyQualifiedName~Rain_alert|FullyQualifiedName~Network_gate|FullyQualifiedName~ShelfSearchTests|FullyQualifiedName~NetworkConsentTests|FullyQualifiedName~AutomaticUpdateTests'
DOTNET_ReadyToRun=0 dotnet test tests/WinOrbit.Tests -c Release -p:EnableWindowsTargeting=true --no-build --filter "$focus"
DOTNET_ReadyToRun=0 dotnet test tests/WinOrbit.Tests -c Release -p:EnableWindowsTargeting=true --no-build --filter "$broad"
cd experiments/music-mode
CHROMIUM_PATH=/usr/bin/chromium node check.cjs
node standalone.cjs /tmp/WinOrbit-Music-Study.html
```

The study check needs Playwright. The export only requires Node and refuses to overwrite an existing file.

## Native acceptance checks

1. On a disposable Windows account, keep the three live-test variables unset. Run `dotnet build WinOrbit.sln -c Release` and `dotnet test tests/WinOrbit.Tests -c Release --no-build`. Compare any failures on a detached base checkout. Preserve the original report's backup and recovery tests.
2. Quit existing WinOrbit instances. Extract the unsigned preview to a writable directory and keep `portable.flag` beside the executable. Enable the shelf tab. Drop two disposable files with the same name from different folders. Search, select each in Explorer, disconnect a test drive, then remove a shelf item. Verify no item runs and no missing path vanishes automatically. Repeat with the shelf hidden, across displays and with reduced motion.
3. With synthetic settings and controlled test endpoints, exercise rapid A → B → A track changes, two islands, an empty track, city and temperature changes, and disabling then re-enabling the master switch mid-request. Check the visible text and ledger for stale responses. Do not use real personal metadata for these checks.
4. With all online features paused, choose only updates and confirm weather and lyrics remain off. Repeat with welcome-screen lyrics. Separately use the master switch to resume saved choices. Confirm settings after restart.
5. Keep release work on hold until the full suite, Windows acceptance checks and installer verification pass. The owner requested local commits. Repository instructions require approval before pushing or publishing.

## Transfer

The source ZIP contains the branch snapshot. The incremental bundle needs a clone containing `75eb851`. From such a clone verify it with `git bundle verify /path/to/WinOrbit-changes.bundle`, then fetch into an unused branch with `git fetch /path/to/WinOrbit-changes.bundle refs/heads/fix/consent-and-recovery:refs/heads/review/winorbit-continuation`. Inspect the diff before merging. Use the accompanying SHA-256 manifest to verify downloaded artifacts. Checksums establish file integrity. The preview is unsigned.
