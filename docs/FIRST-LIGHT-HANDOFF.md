# WinOrbit First Light · engineering handoff

> **History.** This describes one round of work from December 2026 on the `feat/first-light` branch. That work was reviewed, corrected and shipped in 3.0. Versions, test counts and next steps below are from that time; for today see the [roadmap](ROADMAP.md) and the [developer guide](DEVELOPER-GUIDE.md).

The next round of work is covered in [Screen glow and island greetings](EDGE-GLOW-HANDOFF.md), including the newer Windows test results.

## Start here

[First Light](https://github.com/Mahadi-Siraj/WinOrbit/tree/feat/first-light) is a review branch based directly on the unreleased 2.1 work in [liquid-glass](https://github.com/Mahadi-Siraj/WinOrbit/tree/liquid-glass) at `67bf689`. The work concentrates on a person's first few minutes with WinOrbit. They can compare desktop layouts without replacing their widgets, see an island card without playing audio, and keep their personal data under control.

The tested app and tests are at `f95d36a449b535b38351fc54f7ef63cd0209b5e3`. The tour is at `6bc0a0a`. Subsequent handoff changes are documentation only. [Review the code against liquid-glass](https://github.com/Mahadi-Siraj/WinOrbit/compare/liquid-glass...feat/first-light). No merge, version bump, signing, installer publication or release was performed. The app still reports the base version 2.0.0.

**Windows CI passed 938 of 938 tests with zero build warnings and errors.** The native control test used synthetic content. A person still needs to assess the full first run on actual wallpaper, the island on each edge, and the visual effect of changing themes. No retention, conversion or user-preference measurements were made.

## What changed

| Commit | Component | Result |
|---|---|---|
| [408515c](https://github.com/Mahadi-Siraj/WinOrbit/commit/408515c) | AI chat | Scopes custom credentials by endpoint. Stops carrying chat history between services. Rejects stale model-list results. Removes failed, stopped and empty exchanges from future requests. |
| [237b3e0](https://github.com/Mahadi-Siraj/WinOrbit/commit/237b3e0) | Windows notifications | Replaces an immediate Windows-wide clear with confirmation and per-item dismissal of up to 30 listed notifications. Guards in-flight list and logo reads. |
| [a7b0e57](https://github.com/Mahadi-Siraj/WinOrbit/commit/a7b0e57) | Welcome | Replaces three simultaneous live previews and a placeholder with one live selection. Adds the silent Golden Hour card. Restores the initial layout, theme, profile and visibility when returning to the starter selection. |
| [f95d36a](https://github.com/Mahadi-Siraj/WinOrbit/commit/f95d36a) | WPF gallery | Makes the real gallery independently testable. Checks narrow and wide layouts, selection, accessibility names, rendering and redundant clicks on Windows. |
| [6bc0a0a](https://github.com/Mahadi-Siraj/WinOrbit/commit/6bc0a0a) | Offline tour | Five existing product screenshots with keyboard and button navigation. Includes a Node exporter and an optional Playwright check. |

### Welcome and first use

The Home page builds `WelcomeFlow` while `General.WelcomeDone` is false. In `Shell/Pages/Welcome.cs`, `LookStep` captures the starter layout and calls `CreateGallery`. Orbit, Poster, Terminal and Keep it simple reuse `WidgetsPage.SetPreview` with the current wallpaper. Only the selected preview is constructed. When switching, the old widget views stop before the new ones start. The same button retains focus and announces the selection. Below 640 device-independent pixels of gallery width, the controls move below the preview in two columns.

Choosing a layout only changes the preview. **Apply and continue** applies the chosen set, while **Skip setup** keeps changes already applied. Back → Keep it simple → Apply and continue restores the original widget copies, theme ID, island glance, liquid glass choice, active profile and set IDs, widget visibility and matching lettering. This is a restore of the layout fields touched by desktop sets. It does not roll back unrelated choices or restore external applications.

The **Try the island** button appears when the island is showing. It sends `welcome-song` through `IslandController.Demo`. The sample uses the existing locally generated Golden Hour cover and the actual island's song card. It never needs a real track, audio, a provider key or notification access.

### Chat boundaries

Read `Services/AiEndpoint.cs`, `Services/AiChat.cs`, `Services/Network.cs` and the settings handlers in `Shell/Pages/DesktopPages.cs`. The stored custom credential name is derived from the normalized address, retaining port and case-sensitive path distinctions. Local mode accepts loopback only and bypasses HTTP proxies. Built-in online providers retain their usual credential names. A custom host outside this PC requires HTTPS and network access.

**Migration:** the old shared `WinOrbit/AI/custom` credential has no trustworthy destination. WinOrbit leaves it untouched and ignores it. The owner should re-enter a custom key for the intended address and can remove the previous entry in Windows Credential Manager. Changing service, address or key, or disabling the feature, clears in-memory conversation and drafts. Cancellation cannot retract text already delivered to a provider.

### Notification boundaries

See `Services/WinNotifications.cs` and `Island/IslandWindow.Notifications.cs`. Clear all captures every listed record (not only the 30 shown) and the service session before asking once. It rechecks access and fetches each ID again, comparing app, app ID, title, body and creation time. Missing or changed records are skipped. A single failure does not abort the rest. There is no global clear call. Windows still exposes lookup and removal as separate operations, so the tiny interval between them is not atomic. The tests use synthetic notifications and invoke no real dismissal.

## Evidence and reproduction

| Revision | Environment | Evidence |
|---|---|---|
| `a7b0e57` | GitHub Windows runner | [937 passed](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/50855258065) before the gallery rendering test |
| `f95d36a` | GitHub Windows runner | [938 passed, zero skipped](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/50855637550). Gallery widths 840, 420, 640, 639 and 1000. Includes the three desktop set cases that failed loading Windows runtime code on Linux. |
| `8aeefe3` | Separate consent and recovery branch | [562 passed, zero skipped](https://github.com/Mahadi-Siraj/WinOrbit/actions/runs/50855760825). This resolves the earlier report's outstanding Windows unit test run. All seven Linux failures were absent. |
| `6bc0a0a` | Chromium offline | All five screenshots at widths 1200, 900, 768, 390 and 320. Loaded every image, checked horizontal overflow, selection and keyboard wraparound. No HTTP requests during navigation. |

These are separate test runs. Do not add their totals. On Windows with .NET 10, run the same commands as the existing CI workflow from this branch.

```powershell
dotnet build WinOrbit.sln -c Release
dotnet test tests/WinOrbit.Tests -c Release --no-build
```

Keep live integration switches unset. For the [offline screenshot tour](first-look/README.md), use Node to generate one portable HTML file. Its screenshots represent the existing product gallery. They are not captures of the new setup. Its public release link goes to the published version, which may differ from this preview. The browser check loads the HTML contents directly because the cloud browser restricts file URL navigation.

## What remains on a real Windows desktop

1. Use a disposable account or VM. Quit any installed WinOrbit from the tray, extract the unsigned x64 preview to a new writable directory, and leave `portable.flag` beside the executable. Do not reuse a personal Data folder. A portable build still has access to Windows services under that account.
2. Compare the four layouts with a bright and a dark wallpaper at 100%, 150% and 200% scaling. Check the narrowest window, portrait and mixed-DPI displays. Test with Tab, Enter and a screen reader. Verify that browsing alone leaves the actual desktop and previous profile intact.
3. With a track playing and then with no player, try Golden Hour. Verify the demo is silent, real playback continues and the original media display recovers. Test each island edge, shape and reduced motion. Skip setup before applying, then repeat applying and returning to the starting layout.
4. On an isolated Windows account, use dummy custom endpoints and test keys only. Verify endpoint changes, interrupted streams and disabling AI from both settings and the tab picker. With disposable notifications, test revocation, a change during confirmation, a new arrival and a list over 30. Never clear a personal notification center to test this.
5. Use results from real first-time users to assess impact. Useful observations include whether they can find the island preview, compare two looks without losing their layout, and finish setup without assistance. No product tracking was added.

## Branch integration

The earlier [consent and recovery branch](https://github.com/Mahadi-Siraj/WinOrbit/tree/fix/consent-and-recovery) is based on `main` at `75eb851`. Its [handoff](https://github.com/Mahadi-Siraj/WinOrbit/blob/fix/consent-and-recovery/docs/CONTINUATION-HANDOFF.md) covers different work. Both branches now pass their own Windows suites. They have not been merged or tested together. A read-only merge analysis reported 22 conflicting files, including two independent implementations of the shelf UI.

For integration, start a review branch from First Light. Port consent and backup tests before implementation. Preserve Store packaging paths, source-generated native imports, the 2.1 tab picker and the AI-specific network gate. Decide explicitly how to reconcile the 2.1 persistent file and text shelf with the older session-only path shelf. Preserve existing users' files and data. Do not replace the entire 2.1 shelf with the older file or assume backup formats are interchangeable. Repeat Windows CI and the manual checks after integration.
