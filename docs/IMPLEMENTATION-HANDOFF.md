# WinOrbit implementation handoff

> For the newer preview, additional commits and current test results, read the [continuation handoff](CONTINUATION-HANDOFF.md).

## Decision and current status

**Ready for Windows verification. Hold release until that verification passes.** This is a local branch of [Mahadi-Siraj/WinOrbit](https://github.com/Mahadi-Siraj/WinOrbit). It builds in Release, and all 53 focused checks passed in the Linux build environment. There is no Windows desktop test result yet.

The first priority was preserving explicit consent and the ability to recover Windows settings. The next priority was keeping a file and the user's place through an interruption. Music Mode remains a separate comparison experiment. WPF and .NET 10 remain the app stack. The app gained no NuGet dependencies, telemetry or new network destinations.

| Reference | Value |
|---|---|
| Starting and last observed remote HEAD | `75eb85159fb447db1bbbffbf90091f6b5b449c09` on `main` |
| Local branch | `fix/consent-and-recovery` |
| App source used for the portable preview | `20bba9e` |
| Code, tests and experiment reviewed together | `c54c703e542f44e7bafabc15f66a789ce8ce4afd` |
| Diff through that commit | 49 files, 2,981 insertions, 414 deletions, including the standalone study |
| Publication | No push, pull request, release, version bump or signing. The next commit adds only this report. |

There are no changes to `src/` or `installer/` between the portable build revision and the tested code revision. Use `git diff 75eb851..c54c703 -- src tests installer` to review the application without the music experiment. Read `AGENTS.md`, `docs/DEVELOPER-GUIDE.md`, and `docs/ARCHITECTURE.md` before the next implementation pass.

## Commit map

| Commit | Scope | Why it matters |
|---|---|---|
| `75e3c60` | Profiles, clipboard, launcher, native listener | A visual change can no longer authorize or revoke clipboard history, app cards or coding agents. Delayed reads belong to the listener that scheduled them. |
| `e96eec8` | Windows Tweaks, quick controls, command line, Inno Setup | Block writes when a baseline cannot be saved. Keep failed restores available for retry. |
| `bc2ae76` | ZIP export, restore, reset and explicit clipboard switch | Stage data before use, preserve local permissions, and roll back file swaps on a caught failure. |
| `35ea3ee` | File Shelf and screenshot/download cards | Keep a file with one action. Dragging no longer changes the user's pin or switches an open tab. |
| `20bba9e` | Compact activities, keyboard opening and card actions | Match the destination to the visible activity and cancel stale pointer actions. |
| `9fcf940` | `experiments/music-mode/` | Compare two readings of the same recorded instrumental and timed sample text offline. |
| `c54c703` | Test infrastructure and restart coverage | Keep storage tests away from the actual profile and verify consent after a fresh store load. |

## 1. Consent and delayed clipboard reads

**Reproduction.** After introducing a fake listener and reader and extracting the original profile replacement behavior, three regression cases failed. A profile carrying the opposite value flipped the switch in both directions. An old callback delivered after disable and re-enable read a synthetic marker and returned it through `ClipSearch.Find`. All three passed after the fix. This was an isolated reproduction of the decision paths, without a Windows clipboard.

* `Services/Profiles.cs` uses `ForDesktop(saved, current)` for apply and restore. It clones the visual settings and preserves the three current access choices. Capture and profile export use default-off values for these choices. Manual, scheduled, foreground and command-line profile changes share the same apply path.
* `Services/ClipboardHistory.cs` increments a session number on stop/start. Each delayed callback checks the session, listener and setting before reading, after reading and before a retry. A busy clipboard waits asynchronously. Disabling drops unpinned content. Reset and restore rebuild pins from the newly loaded store. Stale copy actions must still refer to a current item.
* `Hub.SetClipboardHistory` applies the choice immediately and flushes storage. A failed save warns that this session's choice might not survive restart. The clipboard listener's native declarations now live in `Interop/Native.cs`.
* `Launcher/LauncherIndex.cs` treats a recognized clipboard query as local only. `ItemKind.Clip` bypasses usage ranking. The launcher clears the query on dismissal and refreshes clipboard rows after changes. The island releases hidden previews. An explicit pin still persists in `data.json` and may be included in a data ZIP.

**Boundary.** Existing `settings.json` remains the source of truth on launch. There is no reliable way to infer whether a previous release saved a switch because of a profile or an explicit choice. This pass does not rewrite historical preferences. A listener registration failure is logged. Check the native private-format handling, listener lifecycle, copy feedback and UI on Windows.

## 2. Windows recovery

The original JSON writer consumed exceptions. A backup could fail silently while the caller continued with Windows changes. The old restore loop also archived the whole record after partial failure.

* `Core/Store.cs` returns the outcome of atomic JSON replacement and retains failed dirty flags for later flushes.
* `WindowsIntegration/TweakRecovery.cs` takes an exclusive lock for a change or restore. Missing state is distinct from corrupt state. The first saved value wins. A batch captures its originals, writes the record and only then invokes the Windows writer. The appearance preset and quick dark-mode toggle use the batch path. Switching Windows to light mode includes the taskbar accent that the switch clears.
* The active file stays in `backups/windows-settings-backup.json`. A `.before-revert-…` snapshot is made before each attempt. After each item, successful entries leave the pending set and failures retain an explanation. Unknown IDs and unavailable wallpaper paths stay pending. A failed checkpoint stops the loop. The last readable checkpoint may include a setting Windows already restored.
* `WindowsIntegration/Tweaks.cs` checks Windows API results for animation, taskbar auto-hide and wallpaper writes. Gradient application requires an available original wallpaper file. The Settings page displays pending items and partial results.
* `App.xaml.cs` and `Program.cs` propagate a nonzero exit status from `--revert-tweaks` when incomplete. `installer/WinOrbit.iss` keeps the data directory if the requested restore fails. The installer script still needs compilation and an uninstall test.

**Boundary.** Writing several OS settings is not one atomic Windows operation. A later OS write can fail after earlier changes. Use the recovery record. Like the base version, this saves logical settings, an accent color and a wallpaper path. It does not reconstruct every raw registry value, automatic color behavior, slideshow or per-monitor wallpaper configuration. There is no conflict detector for subsequent manual changes. Review pending values before retrying. Night light uses a separate existing backup mechanism.

## 3. Portable application data

`Core/DataBackup.cs` accepts root settings and data plus one JSON level under themes, profiles and sets. Recovery files and logs are excluded. Export closes a temporary ZIP before replacing an older export. Restore rejects duplicate accepted entries, stages and deserializes recognized files, preserves local privacy settings, live glass, live wallpaper capture and the three island permissions, then saves a before-restore ZIP. Matching files are swapped with rollback on a caught I/O failure. Unrelated files remain in place.

The settings page reloads clipboard state after reset or restore. Repeated profile loads unsubscribe before subscribing to foreground events. ZIP validation checks known paths and model deserialization. It is not exhaustive semantic validation or a crash-proof multi-file transaction. Use trusted exports. In the event of a power loss during replacement, keep the before-restore ZIP and inspect the target directory before starting again.

## 4. Activity continuity

* `Island/FileShelf.cs` stores session-only paths shared by displays. New references appear first. Case-insensitive duplicates cause no reorder. No automatic eviction happens at item 41. A missing item can be retried or removed. No action here deletes the underlying file.
* `IslandWindow.Files.cs` supplies **Keep on file shelf** on screenshot and download cards when the tab is enabled. `IslandWindow.Shelf.cs` handles the drag hint, accepted effects and keyboard actions. Hover preserves the open tab. A successful drop from compact opens the shelf. Drag-out offers copy/link. The transient drag hold is independent of the explicit pin. Use Enter to open, Delete to remove, and Tab to reach controls. Known runnable file types go to Explorer instead of launching from the shelf.
* `IslandTarget.cs` selects microphone, timer, download, media, then idle. Active media and timer clicks route to their own tabs. A microphone or meter opens Controls. Clicking an in-progress download opens the watched Downloads folder. Disabled destinations fall back to an available tab. Waiting agents take the idle slot. Track changes yield to active work and interactive cards.
* `IslandWindow.Cards.cs` and `IslandWindow.xaml.cs` compare the target at press and release. Every card replacement changes its revision. Old buttons and a completed drag cannot dismiss or invoke a newer card. Keyboard expansion focuses the selected tab.

**Boundary.** Tests exercise the state decisions and path collection. They do not simulate WPF focus, capture, OS drag-and-drop, screen-reader output or touch. Shelf entries are references, so moving the original requires adding the new path. No cross-restart shelf, OCR, ZIP generation from shelf items or universal activity queue was added.

## 5. Listening study

Open `experiments/music-mode/index.html` beside `song.mp3`, or open the separate single-file HTML. Nothing in the application loads it. The soundtrack is an original synthesized 48-second instrumental. The displayed phrases are sample text, without recorded vocals. Both views use the same audio time. The repeated refrain uses the same geometry. An instrumental gap clears the highlights. With timing disabled, the reader gets an untimed transcript.

The browser check passed in headless Chromium. It covers playback, mode swaps, seeking, section looping, repeated geometry, an instrumental break, untimed fallback, layout for 19 positions in English, Bangla and Arabic at six viewport sizes, and absence of HTTP requests. The smallest viewport initially overflowed and was corrected. Desktop and mobile screenshots were also inspected. Run `node check.cjs` from the experiment directory with Playwright and Chromium available. The original rendering and synthesis sources are included. See the experiment README for the reader comparison. No human reading study or Windows music-session test has been done.

## Verification record

Linux x64 used .NET SDK 10.0.405 and the 10.0.16 runtime. Windows targeting was enabled for compilation. For selected tests, the Windows Desktop 10.0.16 managed assemblies were placed in the local SDK's shared runtime folder and ReadyToRun was disabled for the test process. This permits selected managed code to run on Linux. Native WPF and WinRT still require Windows.

| Check | Base `75eb851` | Candidate `c54c703` |
|---|---|---|
| Release compile | Passed | Passed, zero warnings and errors |
| Focused verification | Three failing clipboard cases after isolating the original behavior | 53 passed, zero failed |
| Same broader selection | 130 passed, 15 failed out of 145 | 167 passed, 7 failed out of 174 |
| Full Windows suite | Linux attempt aborted in WinRT finalization | Pending Windows |
| Portable x64 build | — | Published locally, PE32+ GUI x64, ZIP integrity passed. Execution pending Windows |
| Installer | — | Source changed, Inno Setup unavailable here |

The focused checks are included in the wider selection. Do not add the totals. The extra 29 cases come from clipboard consent, ZIP restore, recovery, shelf and activity tests. Eight existing backup checks now call the extracted portable-data helper directly, avoiding the previous WPF page dependency. The seven remaining failures matched the base by test name.

* Five failed loading Windows native runtime code. They were `IslandPipeTests.Card_icons_map_to_a_known_look`, `LauncherReminderTests.A_reminder_card_shows_only_on_its_minute`, `LauncherTimerTests.Done_card_says_what_finished`, and the first-start flow and expert-page visibility cases in `SimpleSettingsAndLiquidToggleTests`.
* `SimpleSettingsAndLiquidToggleTests.A_new_install_starts_with_simple_settings_and_an_old_one_keeps_all` needs the dispatcher and `user32.dll`.
* `LauncherWorldTimeTests.Every_table_zone_exists` could not resolve five Windows time-zone names.
* A separate baseline-only launcher check also treated a Windows backslash path as one filename on Linux. Do not change the Windows expectations to accommodate this host.

### Commands

Use a separate checkout for the baseline. These were the Linux build and selected test commands after installing the local runtime files.

```bash
export PATH=/workspace/dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1
dotnet build WinOrbit.sln -c Release -p:EnableWindowsTargeting=true -m:1 --disable-build-servers
focus='FullyQualifiedName~DataBackupTests|FullyQualifiedName~Backups_never|FullyQualifiedName~TweakRecoveryTests|FullyQualifiedName~SettingsTests|FullyQualifiedName~ClipboardConsentTests|FullyQualifiedName~Clipboard_search|FullyQualifiedName~Clip_prefix|FullyQualifiedName~FileShelfTests|FullyQualifiedName~IslandTargetTests'
broad='FullyQualifiedName~DataBackupTests|FullyQualifiedName~Backups_never|FullyQualifiedName~TweakRecoveryTests|FullyQualifiedName~SettingsTests|FullyQualifiedName~ClipboardConsentTests|FullyQualifiedName~Clipboard_search|FullyQualifiedName~Clip_prefix|FullyQualifiedName~FileShelfTests|FullyQualifiedName~IslandTargetTests|FullyQualifiedName~.IcsImportTests.|FullyQualifiedName~.JitProfileTests.|FullyQualifiedName~.LauncherTimerTests.|FullyQualifiedName~.LauncherReminderTests.|FullyQualifiedName~.LauncherWorldTimeTests.|FullyQualifiedName~.ProfileBrightnessTests.|FullyQualifiedName~.IslandPipeTests.|FullyQualifiedName~.QuickControlTests.|FullyQualifiedName~.AutomaticUpdateTests.|FullyQualifiedName~.FeedbackLinkTests.|FullyQualifiedName~.SimpleSettingsAndLiquidToggleTests.|FullyQualifiedName~.PrivacyTests.'
DOTNET_ReadyToRun=0 dotnet test tests/WinOrbit.Tests -c Release -p:EnableWindowsTargeting=true --no-build --filter "$focus"
DOTNET_ReadyToRun=0 dotnet test tests/WinOrbit.Tests -c Release -p:EnableWindowsTargeting=true --no-build --filter "$broad"
dotnet publish src/WinOrbit/WinOrbit.csproj -c Release -r win-x64 --self-contained true -p:EnableWindowsTargeting=true -p:DebugType=none -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishReadyToRun=true --disable-build-servers -m:1 -o /workspace/scratch/portable
cd experiments/music-mode
CHROMIUM_PATH=/usr/bin/chromium node check.cjs
```

For the portable archive, `portable.flag`, a preview note, the license, README and user/privacy guides were added alongside the EXE. The preview is unsigned. The version field remains 2.0.0. SHA-256 of the tested archive is `f0bd4f8ea61fa44d2c83476fd10e4983099f707f7594ab0b674fd0235ff04287`. SHA-256 of the contained executable is `49340a57bda1a0c9a406e617bc6de1754ab7708336afdd4162cbb65742f643b4`.

## Next work, in order

1. Run the unfiltered suite on Windows 10 2004+ or Windows 11 with the .NET 10 SDK. Keep the optional network, Rainmeter and quick-control live-test switches off. Run the same checks on the base if anything fails. The test project creates a portable flag in its own output and serializes tests that change the process-wide storage location.
2. Use a disposable account or VM with synthetic data. Close existing copies before starting the portable build. Keep its flag beside the executable. Check opt-in, off/on during a pending read, private clipboard formats, clipboard search, manual and automatic profile changes, restore previous desktop, reset, ZIP restore and complete process restart. Confirm pinned text survives and unpinned text disappears.
3. Exercise the recovery workflow in a snapshot VM. Force a write failure before the first change, then interrupt a restore by removing a test wallpaper. Restore the wallpaper, restart and retry. Confirm the previously successful settings do not change again. Compile the Inno script and verify failure exit status preserves the data directory through uninstall. Do not run hardware or OS toggles on an owner's everyday desktop.
4. Hold a screenshot on the shelf, switch applications, change tracks and finish a timer. Retrieve the original file. Repeat on every edge, all island shapes, mixed DPI, Reduced Motion, keyboard-only and touch. Cancel drag-in and drag-out while pinned and unpinned. Check that another card arriving mid-press runs no action on release. Verify the previous tab, focus, the selected shelf item and accessibility announcements.
5. Run the short reader comparison before considering music integration. The AI provider-switching and Windows notification-clearing features described in the planning material were absent from this checkout. Locate a revision with those features before assessing them.

```powershell
dotnet build WinOrbit.sln -c Release
dotnet test tests/WinOrbit.Tests -c Release --no-build
# In a disposable Windows environment with Inno Setup, after tests pass
.\tools\build-release.ps1
```

## Recovery and transfer

Keep the local branch for review. With the incremental Git bundle and a clone containing the base, import the commits without changing main.

```bash
git bundle verify /path/to/WinOrbit-changes.bundle
git fetch /path/to/WinOrbit-changes.bundle refs/heads/fix/consent-and-recovery:refs/heads/review/winorbit
git switch review/winorbit
git log --oneline 75eb851..HEAD
git diff --check 75eb851..HEAD
```

To inspect the original code independently, use `git worktree add --detach ../WinOrbit-original 75eb851`. Do not discard uncommitted work. Switching code revisions does not revert Windows. Use **Windows Tweaks → Revert all** in this preview before reverting code if any system changes were tested. Keep the recovery directory and any before-restore ZIP until every pending item is resolved. Quit the portable preview from the tray before opening the original installed app.
