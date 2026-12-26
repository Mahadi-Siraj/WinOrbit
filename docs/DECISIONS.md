# Decision log

Decisions that shape WinOrbit, with the reason for each, so they aren't argued again by accident. Newest at the top of each section. To change one, add a new line that replaces it (and say why) rather than editing history. The owner makes product calls; the reasons often come from [research/](research/README.md).

Status: **Decided** · **Proposed** (recommended, waiting for the owner) · **Waiting** (needs the owner's call) · **Replaced**.

## Product

| Date | Decision | Status | Why |
|---|---|---|---|
| 24 Dec 2026 | **No dock and no Taskbar-free mode.** The Windows Tweak that hides the taskbar stays. | Decided (owner) | Windows' taskbar can be hidden but not removed, so a dock at the bottom would share its edge, and few people would use one at the side. |
| 11 Dec 2026 | **Taskbar-free mode** is the next headline: WinOrbit should let people get rid of Windows' taskbar and its wasted space. Built within the rules: Windows' documented auto-hide plus WinOrbit's own dock (pinned and running apps, window previews), the launcher for Start, and the island's Status glance for the clock, Wi-Fi and battery. Replaces the earlier "taskbar replacement: not planned". | Dropped 24 Dec 2026 (owner) | People stack separate tools to fix the taskbar's look and space. Auto-hide and window switching use documented APIs; nothing is injected into Explorer. Other apps' tray icons stay out of reach (no API), so the guide must say so. |
| 11 Dec 2026 | Replacing Windows' own volume and brightness pop-up is on hold. | Waiting | The island already shows its own meter (`IslandSettings.VolumeHud`). Hiding Windows' pop-up means reaching into shell windows: fragile, and close to the "no disruptive Windows tweaks" rule. Recommendation: leave Windows' pop-up alone. |
| Dec 2026 | The game bar ships without an FPS counter. | Decided | FPS needs present events from Windows' event tracing (admin, or the Performance Log Users group) or code inside the game. WinOrbit uses neither. |
| 3 Dec 2026 | Phone ↔ PC file transfer by QR code: rejected. | Decided | The owner judged it not useful, and it would be the first thing in WinOrbit that other devices could reach. |
| 3 Dec 2026 | Build the nine competitor gaps plus the game bar (copy text, AI usage, notifications, capture and recording, music view, pipe live activities, AI chat, palettes, game bar), to "big brand" polish. | Decided (built for 3.0) | From the competitor test of 21 island apps; see the roadmap. |
| 3 Dec 2026 | Calm motion is the default; Lively is the option. | Decided | Calm follows how Apple's island moves (studied frame by frame). Restful to watch all day, and fewer frames cost less CPU. |
| Nov 2026 | AI chat only as an opt-in tab, with a model on your PC or your own key. Never on by default, never with a WinOrbit account. | Decided | Asked for in comments; costs nothing while off; keys stay in Windows Credential Manager. |
| 25 Dec 2026 | WinOrbit's own windows are translated: Spanish first, then more languages in the Latin and Cyrillic alphabets. Right-to-left and Asian scripts wait. | Decided (replaces "later, not now", Nov 2026) | People asked for it. The texts live in one file per language and a test fails when one is missing, so it stays maintainable. Right-to-left needs mirrored layouts, and the island's type is not drawn for Asian scripts yet. |
| 25 Dec 2026 | Commands typed in the launcher stay in English in every language. | Decided | Each command is a small parser with its own tests; translating words like `timer 10 min` well is a job of its own. |
| 2.0 | The update check is opt-in, asked once, at most every 48 hours, and never installs anything by itself. | Decided | Replaces "only when clicked". Users asked to be told about updates; privacy stays intact. |
| 2.0 | The Clock glance stays the default; Eyes is opt-in. | Decided | Desktop pets are the first thing most people turn off. |
| Nov 2026 | Live radio: rejected. | Decided | Stream licensing and always-on network go against WinOrbit's principles. |
| Nov 2026 | Not planned: song recognition (no free official service), Discord call controls (needs an approved client), a web drawer (needs WebView2, a package), a built-in Rainmeter engine. (A taskbar replacement was on this list until 11 Dec 2026, and is back on it since 24 Dec 2026; see above.) | Decided | Each breaks a rule or needs something WinOrbit can't get. |
| 17 Nov 2026 | No taskbar styling or transparency through Explorer. | Decided | Windows 11 ignores the documented call on its taskbar (tested); TranslucentTB-style results need code injected into Explorer. |

## Engineering

| Date | Decision | Status | Why |
|---|---|---|---|
| 11 Dec 2026 | `global.json` pins SDK 10.0.404 with `rollForward: latestFeature`. | Decided | Visual Studio 2026 installed a .NET 11 SDK. Without the pin, builds would quietly use it. |
| Dec 2026 | Notifications in the GitHub builds ask Windows every 2 s (10 s while quiet). | Decided | Unpackaged apps get no change events, and Windows' notification database raises no file notices (tested). The Store package gets real events. |
| 2.0 (Nov 2026) | .NET 8 → .NET 10 (LTS, supported to Nov 2028). | Decided | Longer support, newer runtime. Shipped in 2.0. |
| 1.0 (Nov 2026) | WPF on .NET, not WinUI 3, Electron or WebView. | Decided | Transparent, click-through overlay windows, low idle cost, no extra runtime. Full reasoning: [ARCHITECTURE.md](ARCHITECTURE.md). |
| 1.0 | **No NuGet packages in the app.** | Decided | Nothing third-party to audit, update or be attacked through. The test project may use test packages. |
| 1.0 | No admin rights, no DLL injection, no hooks inside other processes, no system-file patches, nothing that weakens Windows security. | Decided | The core promise. Features that need these are not built. |
| 1.0 | No network by default; every request goes through `Services/Network.cs`, behind its own switch, and is listed in [PRIVACY.md](PRIVACY.md). | Decided | Privacy is part of the product. |
| 1.0 | All native calls in `Interop/Native.cs`, as `[LibraryImport]`. | Decided | One file to audit; source-generated marshalling. |
| 1.0 | Prefer Windows' change notifications over polling, and stop work nobody is looking at. | Decided | Idle cost near zero is a feature. |

## Releases and trust

| Date | Decision | Status | Why |
|---|---|---|---|
| 11 Dec 2026 | Release only from a deliberately pushed `v*` tag, with a GitHub environment that needs the owner's approval click. | Proposed | Today any push to `main` that changes `VERSION` publishes. A tag plus approval makes a release impossible by accident. See [research 06](research/06-quality-security-release.md). |
| 11 Dec 2026 | GitHub secret scanning on. | Decided (on) | Free protection against committing a key. |
| Nov 2026 | Signing: the Microsoft Store (Microsoft signs Store packages) plus the SignPath Foundation application for the GitHub builds. Never pay for a certificate for now; never claim a build is signed when it isn't. | Decided | Free routes first. Unsigned builds stay labelled as unsigned. See [CODE_SIGNING_POLICY.md](../CODE_SIGNING_POLICY.md). |
| Nov 2026 | Every release lists SHA-256 checksums; builds happen only on GitHub Actions. | Decided | People can check what they downloaded; nothing is built on a personal PC. |
| Nov 2026 | Docs, releases and posts are in English only. | Decided | One maintainer. |
| 2.0 | Promo videos: calm product-launch style (cards, kinetic type, about 60 s, the top 3–5 features). | Decided | Heavy phonk-style edits were tried and rejected. |

## How the work is done

| Date | Decision | Status | Why |
|---|---|---|---|
| 11 Dec 2026 | The owner directs; Claude Code writes the code. Default model Opus 5.5 at high effort; Sonnet 5.5 for mechanical edits. | Decided | See [PLAYBOOK.md › Model and effort](PLAYBOOK.md#model-and-effort). Not yet proven by the A/B test in research 01. |
| 26 Dec 2026 | The next release is called 3.0 (it was planned as 2.1). | Decided | Music Mode, the Dashboard and live liquid glass make it more than a small step. |
| 11 Dec 2026 | Project skills (`/winorbit-feature`, `/winorbit-verify`, `/winorbit-measure`, `/winorbit-ui-check`, `/winorbit-release-check`) and path rules in `.claude/`. | Decided | Same checks every time; release checks run only when asked. |
| 11 Dec 2026 | Never commit, push or publish without the owner's OK for that specific action. Force-push is blocked in the project settings. | Decided | Public actions can't be taken back. |
| 11 Dec 2026 | Real-machine tests back up and restore settings, data and themes (`tools/user-data.ps1`), capture only WinOrbit's own windows (`tools/winshot.ps1`), and drive the app through UI Automation, not the owner's mouse and keyboard. | Decided | The development PC is the owner's own PC. |
