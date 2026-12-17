# Contributing to WinOrbit

Thanks for helping. Bug reports, ideas and pull requests are all welcome.

## Reporting bugs and ideas

- **Bugs:** [open a bug report](https://github.com/Mahadi-Siraj/WinOrbit/issues/new?template=bug_report.yml). Include your WinOrbit and Windows versions; a screenshot or the log from *About & Diagnostics → Open log folder* helps a lot. *About & Diagnostics › Report a bug or share an idea* fills in your setup for you.
- **Ideas:** [suggest a feature](https://github.com/Mahadi-Siraj/WinOrbit/issues/new?template=feature_request.yml), or start a thread in [Discussions](https://github.com/Mahadi-Siraj/WinOrbit/discussions).
- **Security problems:** please report privately — see [SECURITY.md](SECURITY.md).

## Building

You need Windows 10 (2004+) or 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). `global.json` pins SDK 10.0.404 and rolls forward to newer 10.0 feature bands, so having a .NET 11 SDK installed as well is fine.

```powershell
Get-Process WinOrbit -ErrorAction SilentlyContinue | Stop-Process   # a running copy locks the exe
dotnet build WinOrbit.sln
dotnet test tests\WinOrbit.Tests        # 833 tests, must stay green
.\tools\build-release.ps1               # optional: installer + portable zip (needs Inno Setup 6)
```

Where to start reading:

| Doc | What it gives you |
|---|---|
| [docs/DEVELOPER-GUIDE.md](docs/DEVELOPER-GUIDE.md) | The code folder by folder, how the island works, recipes for a live activity, an island tab or a setting |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Why it is built this way |
| [docs/DESIGN-SYSTEM.md](docs/DESIGN-SYSTEM.md) | Sizes, theme colours, motion and the widget look, so new UI matches |
| [docs/PLAYBOOK.md](docs/PLAYBOOK.md) | How work gets done: priorities, the definition of done, release gates |
| [docs/DECISIONS.md](docs/DECISIONS.md) | Decisions already made, so they aren't argued again |
| [AGENTS.md](AGENTS.md) | The short rule list (also read by AI coding tools) |

## Pull requests

1. Fork the repo and create a branch from `main`.
2. Keep the change focused — one fix or feature per pull request.
3. Put decision logic in small `internal static` functions and add tests for them in `tests/WinOrbit.Tests` (the test project sees internals). A bug fix comes with a test that failed before the fix.
4. Make sure `dotnet build` has no warnings and `dotnet test` passes.
5. Describe what you changed and how you checked it; add a screenshot for anything visual (dark and light).
6. Update the [user guide](docs/USER-GUIDE.md) for anything a user can see, and the [privacy audit](docs/PRIVACY.md) if it reads personal data or goes online.

The pull request template has the full checklist. The [playbook's definition of done](docs/PLAYBOOK.md#definition-of-done) is the same list with the reasons.

## Ground rules

WinOrbit has a few promises every change has to keep:

- **Light:** no Electron or WebView, no polling while nothing is visible, and **no NuGet packages in the app**. Prefer Windows' own change notifications; stop any work nobody is looking at.
- **Private:** no telemetry. Anything that goes online is off by default, has its own switch, goes through the network gate (`Services/Network.cs`) and shows up in the request ledger and [PRIVACY.md](docs/PRIVACY.md).
- **Safe:** no admin rights, no DLL injection, no hooks inside other processes, no patching of system files, and no disabling of Windows security features. Native calls go in `Interop/Native.cs` as `[LibraryImport]`.
- **Compatible:** settings get new properties with safe defaults; old settings files must keep loading. Island changes must work on all four screen edges, every shape, and with Reduced Motion on.
- **Honest:** never present a placeholder or partial feature as finished. Mark it clearly in the UI and docs. Builds are not code-signed; never say they are.

By contributing, you agree that your work is licensed under the [GPL-3.0](LICENSE), and that you follow the [Code of Conduct](CODE_OF_CONDUCT.md).
