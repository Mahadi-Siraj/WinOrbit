# Security policy

## Supported versions

Only the latest release of WinOrbit receives fixes. Please update before reporting.

| Version | Supported |
|---|---|
| Latest release | ✅ |
| Older releases | ❌ |

## Reporting a vulnerability

**Please do not open a public issue for security problems.**

Report it privately through GitHub instead:
[**Report a vulnerability**](https://github.com/Mahadi-Siraj/WinOrbit/security/advisories/new)
(Security tab → *Report a vulnerability*).

Useful details to include:

- the WinOrbit version and your Windows version/build,
- what an attacker could do and what they would need (local access, a crafted file, a network position…),
- steps to reproduce, or a proof of concept.

You can expect an acknowledgement within a week. Once a fix is released, the advisory is published and you are credited unless you prefer otherwise.

## Scope and design

WinOrbit is built to keep its attack surface small. Reports that break these promises are especially welcome:

- installs per user, with no admin rights and no services or drivers;
- no DLL injection into other processes, no hooks inside other processes and no patching of system files;
- no network connections by default — every optional online feature is opt-in, goes through one network gate (`Services/Network.cs`) and is listed in the in-app request ledger ([privacy notes](docs/PRIVACY.md));
- no telemetry;
- no NuGet packages in the app, so there is no third-party code to compromise in the supply chain.

Parts that handle input from outside WinOrbit, and what limits them:

| Part | Limits |
|---|---|
| The local pipe `\\.\pipe\WinOrbit.Island` (cards, live activities, coding agents) | Off by default; doesn't exist while off. Current Windows user only, remote clients refused, one line of at most 2048 bytes, rate-limited, plain text only from closed lists of icons and colours, never opens or runs anything. Format: [docs/PIPE-PROTOCOL.md](docs/PIPE-PROTOCOL.md). |
| `WinOrbit.exe --agent` (coding-agent hooks) | Keeps a title, a folder name and a few words from the hook's JSON, nothing else. Silent on stdout and always exits 0. |
| AI chat | Off by default. API keys are kept in Windows Credential Manager, never in `settings.json` or the logs. Online services need HTTPS; plain HTTP is allowed only to this PC. Only an allow-list of headers is sent. |
| Imported files (`.ics` calendars, `.winorbitset` desktop sets, themes) | Parsed as data; sets have private options stripped and values cleaned and clamped. |
| Rainmeter `.rmskin` packages | Shown first (including any plugin DLLs, with a warning), then handed to Rainmeter's own installer. WinOrbit never loads them. |
| Screen capture, OCR and recording | Run only when you press the shortcut; everything stays on this PC. |

Out of scope: problems that need an attacker who already has admin rights or full control of the user's account, and SmartScreen warnings (releases are not code-signed; see the [code signing policy](CODE_SIGNING_POLICY.md)).
