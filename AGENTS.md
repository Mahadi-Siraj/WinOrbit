# Notes for AI coding agents

Start with [docs/DEVELOPER-GUIDE.md](docs/DEVELOPER-GUIDE.md), but don't read it whole: list its headings (`Select-String '^#' docs\DEVELOPER-GUIDE.md`), then read the code map and only the sections your task touches. Read more if anything is unclear. Treat the other documents below the same way. The guide maps the code, explains how the Dynamic Island works, and gives step-by-step recipes for adding a live activity, an island tab or a setting. [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) explains why it is built this way. [docs/PLAYBOOK.md](docs/PLAYBOOK.md) is how work gets done here: priorities, the definition of done, release gates, model choice and the project skills (`/winorbit-feature`, `/winorbit-verify`, `/winorbit-measure`, `/winorbit-ui-check`, `/winorbit-release-check`). The evidence behind it is in [docs/research/](docs/research/README.md). Also: [docs/DESIGN-SYSTEM.md](docs/DESIGN-SYSTEM.md) (colours, sizes, motion: use these for any UI), [docs/PIPE-PROTOCOL.md](docs/PIPE-PROTOCOL.md) (the local pipe's exact format) [docs/DECISIONS.md](docs/DECISIONS.md) (decisions already made; check before reopening one) and [docs/FEATURES.md](docs/FEATURES.md) (the feature checklist: tick a box when a feature ships).

## Commands

```powershell
Get-Process WinOrbit -ErrorAction SilentlyContinue | Stop-Process   # a running copy locks the exe
dotnet build WinOrbit.sln
dotnet test tests\WinOrbit.Tests                                    # must stay green
.\tools\build-release.ps1                                           # full release build into .\artifacts
```

WPF on .NET 10 (LTS), Windows only, no NuGet packages in the app (keep it that way). Target framework `net10.0-windows10.0.19041.0`, C# 14.

## Rules

* **Never** add DLL injection, hooks inside other processes, system-file patches, admin requirements or anything that weakens Windows security.
* **No network access by default.** Every request goes through the network gate in `Services/Network.cs`, behind its own off-by-default switch, and is listed in [docs/PRIVACY.md](docs/PRIVACY.md).
* Prefer Windows change notifications over polling. Stop any work nobody is looking at.
* P/Invoke goes in `Interop/Native.cs`, as `[LibraryImport]` (rules in the developer guide).
* Put decision logic in small `internal static` functions and add unit tests for them (the test project sees internals).
* Settings: add properties with safe defaults to `Core/Models.cs`; old settings files must keep loading.
* Island changes must work on all four screen edges, every shape, and with Reduced Motion on.
* Update the user guide (and privacy audit, if relevant) with any user-visible change. Never call a placeholder finished.
* Builds are not code-signed; never say they are.

## Testing on a real machine

* User settings and data live in `%APPDATA%\WinOrbit\settings.json` and `data.json`. Back both up before a test that changes them and restore them afterwards. Use `tools\user-data.ps1 -Backup/-Restore -To <folder>`; it covers the `themes` folder too. Capture only WinOrbit's own windows, with `tools\winshot.ps1`.
* Do not toggle the user's real Wi-Fi, Bluetooth, airplane mode, dark mode or night light without asking. Use the island's `Demo()` previews (Settings › Dynamic Island › Preview) instead.
* `WinOrbit.exe --startup` starts it without opening the main window.

## Git and releases

* Never commit secrets, personal data, local settings files or the build output in `artifacts/`.
* Releasing = change `VERSION`, add a "New in x.y" section to `.github/release-notes.md`, push to `main`. GitHub Actions builds and publishes the release. Ask the owner before pushing or publishing.
