# Parts XI–XIII: testing and QA, security and privacy, distribution and releases

Answers to topics 60–72. Labels and sources are explained in [README.md](README.md).

---

## 60. What the unit tests prove

**What the tests cover (60.01–60.06) [Measured].**

* The README says "267 unit tests". Today there are **448 test methods running as 833 cases**, so the README is stale.
* They test **decision logic**: layout maths, parsing, colour contrast, settings migration, thresholds. That is valuable and cheap.
* They do **not** test:
  * Windows integration (media sessions, audio, radios, capture);
  * rendering;
  * threading;
  * real hardware.
* Tests **can** pass while users see serious bugs. Example: every 2.1 feature passed its unit tests, and the light-mode activity ink was still unreadable until a screenshot showed it (§63).
* Coverage percentage is unknown. Run `dotnet test --collect:"XPlat Code Coverage"` (built into the test SDK, no new package in the app) and read the summary. Expect roughly 25–40 % line coverage, concentrated in `Core`, `Design` maths and parsers.
* **Highest-risk code with little coverage:**
  * `LiveGlass`;
  * `IslandWindow` partials (UI state);
  * `AudioDevices` / `IPolicyConfig`;
  * `WinNotifications`;
  * `Recorder`;
  * `IcsImport` recurrence.

**Test quality (60.04–60.11).**

* **Behaviour vs implementation:** most tests call `internal static` functions with inputs and check outputs. That is behaviour-level and good.
* **Trivial or redundant tests:** some likely exist, for example tests that just restate a constant. Mutation testing finds them.
* **Mutation testing:** **Stryker.NET** (`dotnet tool install -g dotnet-stryker`, a dev tool, not an app dependency) changes the code (flips `<` to `<=`, deletes lines) and checks that some test fails. Surviving mutants are blind spots. Run it on one folder at a time; a full run is slow.
* **Determinism:** tests that read `DateTime.Now`, the real file system or the registry can flake. Inject clocks and paths.
* **Async and failure paths** are under-tested. Add tests that feed malformed input (bad JSON, bad LRC, bad ICS, oversized pipe messages) and assert "no throw, sensible fallback".

**What isn't tested yet (60.12–60.14).**

* **Interop boundaries:** wrap each Windows call behind a small interface where logic depends on it, and test the logic with fakes.
* **Settings migration:** the fixtures folder holds old settings files and tests that they still load. Keep adding one per release.
* **Privacy:** a test can enforce "no `HttpClient` outside `Network.cs`" by scanning the source. Add it.

**Is AI testing its own assumptions? (60.15) [Challenge].** Yes, partly. When the same AI writes the code and the test, the test often encodes the same assumption. Defences:

1. Write the test first from the **user-visible requirement** (the acceptance criterion).
2. Use a **different session or model** to write adversarial tests for the feature without seeing the implementation.
3. Use mutation testing.

**What a senior engineer would add first (60.16).**

* Malformed-input tests for every parser.
* A settings-corruption test.
* Architecture tests (§35.14).
* A start-up smoke test: launch the real exe with `--startup`, wait 15 s, close it with `--quit`, and assert a clean exit with no errors in the log.
* A UI smoke test with FlaUI (§61).

## 61. Integration testing and desktop UI automation

**Where integration tests are needed (61.01–61.04).**

* Media: drive a real player (Windows Media Player with a local file), or a tiny test app that publishes a `SystemMediaTransportControls` session, and check that WinOrbit's `NowPlaying` updates.
* System controls: test read-back of volume and mute only. Don't toggle radios or night light in tests (AGENTS.md).
* Device changes: simulate them through a fake provider. Real hardware events can't be scripted reliably.

**Tools (61.05–61.08) [C].**

* **FlaUI** (MIT, UIA3) is the maintained .NET option for WPF UI Automation.
* **WinAppDriver** is effectively **unmaintained**; the Appium Windows Driver README says Microsoft hasn't maintained it for years ([Appium Windows driver](https://raw.githubusercontent.com/appium/appium-windows-driver/master/README.md)). Avoid it.
* Claude can write and run FlaUI tests from the command line, because they are ordinary `dotnet test` projects.
* Put them in a separate `tests/WinOrbit.UiTests` project, so the zero-package rule for the **app** stays intact.

**Visual regressions (61.09–61.10).**

* **Layout and clipping:** UIA gives element bounds, so assert that no text element's bounds exceed its parent's.
* **Screenshot comparison:** WinOrbit already captures its own windows with `PrintWindow` (scratch `WinShot.cs`; promote it into `tools/`).
  * Compare to approved baselines with a tolerance (per-pixel ΔE plus the % of pixels changed).
  * Baselines must be per theme × light/dark × edge.

**Animation, latency, speed (61.11–61.13).**

* **Animation regressions:** the 19 Nov capture tool records frames and the island width per frame. Turn it into a repeatable test that reports "moving frames on time %" and settle time.
* **Interaction latency:** timestamp the input (`SendInput` from the test) and detect the first changed frame.
* **Rapid interaction:** FlaUI loops, as in the stress test (§38.15).

**Accessibility, scaling, flaky tests (61.14–61.16).**

* **Accessibility:** Accessibility Insights for Windows (Microsoft, free) runs automated UIA checks: names, roles, focusability, contrast.
* **Scaling:** DPI can't be changed per test without a logoff. Use a VM per DPI, or rely on testers.
* **Flaky UI tests:** retry once, quarantine if still flaky, and never let a flaky test block a release silently.

**What still needs people and real devices (61.17–61.18) [Challenge].** Automation cannot replace real devices for GPUs, laptops, touch, monitors and taste. Humans must judge:

* "does it feel premium";
* first-run comprehension;
* motion feel;
* real hardware.

## 62. Hardware testing and beta testing

**Minimum before calling a release stable (62.01–62.02).**

* At least **3 machines**:
  * your desktop (NVIDIA, 1080p 60 Hz);
  * a laptop with an Intel or AMD iGPU and battery;
  * any machine with a second monitor or 150 % scaling.
* Plus a **Windows 10 22H2 VM** for the start-up and basic-feature smoke test.

**Wider coverage (62.03–62.06).**

* Beta testers should cover:
  * AMD GPUs;
  * Intel Arc or iGPU;
  * 4K at 150–200 % scaling;
  * 144 Hz+ refresh;
  * ultrawide;
  * touch;
  * ARM64 (optional).
* Low-end: 8 GB RAM, a 4-core CPU, an iGPU.

**Virtual machines (62.07–62.08).**

* Your PC runs **Windows 11 Home**, so Hyper-V and Windows Sandbox are **not available** (they need Pro or higher).
* Use **VirtualBox** (free) for Windows 10/11 VMs, with Microsoft's free evaluation images.
* VMs test install, start-up, settings, DPI and multi-monitor (virtual displays).
* They **can't** test GPU shaders realistically, battery or real refresh rates.

**Running a beta (62.09–62.13).**

* A GitHub "beta" pre-release channel (pre-releases don't trigger "latest").
* An issue template that asks for: Windows version and build, GPU, monitors and scaling, laptop or desktop, WinOrbit version, and steps.
* About & Diagnostics already produces a system summary to paste.
* **Is it WinOrbit or Windows?** Repeat with WinOrbit closed; check whether it also happens in safe mode (§59.22).

**Validating feedback and coverage (62.14–62.16).**

* Act on feedback only after reproducing it or seeing it from two or more people.
* For a compatibility claim, require at least 3 independent successful reports per configuration class.
* **[Challenge] Beta before stable.** Ship experimental features to a beta channel first, not straight to everyone. The December batch (9 features) should go out as **2.1 beta** before 2.1 stable.

## 63. Checking that the AI actually finished

**What a "done" report must contain (63.01–63.08).** Every task ends with:

1. **What changed** — files and a one-line reason each.
2. **What was run** — exact commands and their results (test counts, build warnings).
3. **What was looked at** — screenshots of every changed visual in dark **and** light, on every affected edge or shape (send them).
4. **What was measured** — before/after numbers when performance could change.
5. **What was not tested, and why.**
6. **How to undo it** — the commit or files.

Sessions in December followed this (palette screenshots, game bar on 3 corners). It should be written into the playbook so it's always done.

**Catching unverified claims (63.09–63.13).**

* Claude must use the words **"ran"**, **"measured"** and **"looked at"** only for things it actually executed, and **"inspected"** or **"expect"** for things it only read.
* You can check: ask "show me the command output", or look at the transcript's tool calls.
* **Performance claims:** a raw JSON file in `docs/` or the scratchpad, plus the script that made it.
* **Root cause:** the report must name the cause ("X happened because Y") and show a test that failed before the fix and passes after.
* **Silent removals:** `git diff --stat` plus a scan of deleted lines. `/code-review` has a "removed-behaviour" angle.

**Independent review (63.14–63.16) [Challenge].**

* For big changes, run `/code-review` (built in) in a **fresh session**, ideally on a different model or effort level.
* The same AI that wrote a bug is **less** likely to spot it in the same context. A fresh context helps; a different model helps more.
* Independent review is not proof — it is another filter.

**Compiling is not finishing (63.17).** "It builds" proves nothing about behaviour. Done means the user-visible behaviour was **observed**.

**Definition of done (63.18).** See [../PLAYBOOK.md](../PLAYBOOK.md#definition-of-done).

## 64. Release gates

**Gates for every release (64.01–64.11).**

* All tests pass. Build warnings are not increased.
* Smoke checklist on the real installed build, 10 minutes:
  * start;
  * the island on each edge;
  * media;
  * Control Centre;
  * theme switch light/dark;
  * open every settings page;
  * quit.
* Idle benchmark (5 min) inside the budgets (§43).
* Settings-migration fixtures pass.
* The installer installs, upgrades over the previous version, and uninstalls cleanly.
* A security review (`/security-review`) for releases that touch input parsing, the pipe, the network, capture or the clipboard.
* A compatibility note: what was tested on what.
* **No open "crash" or "data loss" issues.** Cosmetic issues may ship.
* Experimental features are off by default and labelled.

**Release candidates and hotfixes (64.12–64.13).**

* Minor versions: a beta, then stable after at least 7 days without new crash reports.
* Hotfixes: a minimal diff, tests plus a smoke test, no new features.

**Release frequency (64.14) [Challenge].** Releasing 1.0 → 2.0 in about 10 days (17–25 Nov 2026) was fast. Frequent releases are fine **if** each passes the gates. It looked productive, but the test matrix stayed one PC.

**Automating the gates (64.15).** Two safeguards:

* GitHub branch protection on `main` (requires the CI status check). You set this in GitHub settings; it needs your OK.
* A project hook that asks before `git push` (see the [playbook](../PLAYBOOK.md#guard-rails)), so Claude can't push without you seeing it.

---

## 65. WinOrbit's privacy claims

**Telemetry and default network use (65.01–65.04) [Measured].**

* **Zero telemetry:** there is no analytics code, and all outbound requests go through `Services/Network.cs` behind per-feature switches, listed in PRIVACY.md. Idle had **0 TCP and 0 UDP sockets** (18 Nov measurement).
* **Zero network by default:** true for WinOrbit's own code, as long as every optional feature defaults off. Verify after each release: run the app for 10 minutes with the defaults, then check `Get-NetTCPConnection -OwningProcess (Get-Process WinOrbit).Id`.
* **Windows' own traffic is not WinOrbit's:**
  * SmartScreen checks a downloaded installer when it is launched;
  * certificate revocation checks happen for signed binaries;
  * the Store and winget have their own traffic;
  * WinRT media thumbnails come from the player app.

  None of it is WinOrbit's code, but PRIVACY.md should say so.

**What leaves the PC per feature (65.05–65.08).**

| Feature | What is sent |
|---|---|
| Weather | The typed city name (geocoding) and lat/long rounded to 3 decimals, to Open-Meteo |
| Lyrics | Artist, title, album and duration, to LRCLIB |
| Update check | A GitHub API request (IP plus user agent) |
| AI chat | Your prompts, to the provider you chose |

Every provider sees your IP address. PRIVACY.md lists these; keep it exact.

**Switching off and logging (65.09–65.11).**

* Turning a feature off must cancel in-flight requests (pass a `CancellationToken` from the switch).
* The **request ledger** (already in the app) lets users see every request. That is the strongest privacy feature a rival can't easily fake.

**Third-party policies (65.12).** Open-Meteo, LRCLIB and GitHub each have a public privacy policy. Link them in PRIVACY.md.

**README and update checks (65.13–65.14) [Challenge].**

* The README says *"no … automatic update checks"* and *"Check for updates only runs when you click it"*. **2.0 added an opt-in automatic check** (`Services/Updates.cs`, `SetAutomatic`), so the README sentence is out of date. Fix it: "automatic update checks are off unless you turn them on".
* "Zero telemetry" is **not** the same as "never online". The README should keep both statements separate.

**Keeping the claims true (65.15–65.17).**

* A unit test that forbids `HttpClient`, `WebClient`, `Socket` and `Dns` outside `Network.cs`.
* A CI step that greps for URLs in source and compares them to an allow-list in PRIVACY.md.
* An independent audit would check these, the pipe ACL, the clipboard exclusions and capture handling.
* Users can verify without reading code: the in-app ledger plus TCPView.

## 66. Application security and threat model

**What can be attacked (66.01–66.10) [Measured + Inference].**

| Surface | Risk | Current defence | Gap |
|---|---|---|---|
| Named pipe | Local process sends fake or oversized messages | `PipeOptions.CurrentUserOnly`, `MaxBytes`, sanitising control chars (`IslandPipe.cs`) | Add a rate limit; fuzz test |
| Clipboard history | Captures secrets | Honours the exclusion formats; memory-only; opt-in | Clear on lock; secret-pattern skip |
| Desktop capture (live glass, OCR, recording) | Sensitive screen content | In memory; capture exclusion; user-initiated for OCR and recording | Document; never write frames to disk except the user's own recordings |
| Audio (meter, recording) | Eavesdropping | Peak meter only; recording is explicit | — |
| Theme and set import (JSON) | Malformed or huge files, path tricks | `System.Text.Json` | Size limit (e.g. 1 MB), clamp values, never follow paths outside the user's folders |
| `.ics` import | Huge files, recurrence bombs | Hand-written parser | Limit expansion (e.g. ≤ 1,000 instances per event) and file size |
| Images (wallpaper, art) | Malformed images | Windows WIC decoders (kept patched by Windows Update) | Decode at size, catch failures |
| Launcher | Command injection | `ShellExecute` on indexed items; custom calculator | Never pass user text to `cmd`/PowerShell |
| Shelf | Running executables | Opens through the shell (Windows' warnings intact) | — |
| AI chat | Prompt injection from content; API keys | Opt-in; key stored locally | Store the key with DPAPI (`ProtectedData`), never in plain JSON |
| Update check | Spoofed release | HTTPS to GitHub | Verify the signature once signed (§71.09) |

**Input handling (66.11–66.17).**

* Validate all untrusted input at the boundary: size limits, type checks, clamping.
* Reject `file:`, `javascript:` and unknown URL schemes when opening links.
* Distinguish executables by extension **and** by `AssocQueryString`.
* The pipe is current-user only.

**Settings and logs (66.18–66.19).**

* `settings.json` is in `%APPDATA%`, protected by the user's account. That's normal.
* Logs must never include clipboard text, notification text, window titles of non-player apps, or API keys. A unit test can grep the `Log.*` call sites for risky fields.

**Reviews and safe testing (66.20–66.21).**

* Run `/security-review` before each release. A third-party audit is unrealistic without funding; maybe through an open-source security programme later.
* Run fuzzing and security tests inside a VM.

**No admin is not the same as safe (66.22) [Challenge].** No admin rights limits the damage to the user's account, which is still where all their files and sessions are.

**Unverified AI security decisions (66.23) [Challenge].** Some security decisions were made by the AI and never checked by a second reviewer. Run `/security-review` plus one human or second-model review of the pipe, clipboard and import code.

## 67. Security of AI-assisted development

**Claude's reach on this PC (67.01–67.05) [B: Claude Code docs].**

* On native Windows, Claude Code **runs commands unsandboxed** ([sandboxing docs](https://code.claude.com/docs/en/sandboxing.md)). The sandbox needs WSL2. So Claude can read anything your account can: other projects, browser data on disk, `.env` files.
* **Mitigations:**
  * deny rules in settings for sensitive paths;
  * never keep tokens in plain files inside repos;
  * `gh` stores its token in Windows Credential Manager (good).

**Prompt injection and third-party skills (67.06–67.09) [C: 2026 research].**

* Prompt injection through repo files and web pages is real. Malicious skills are a measured problem:
  * about 157 behaviourally confirmed malicious skills among about 98,000 studied ([arXiv 2602.06547](https://arxiv.org/pdf/2602.06547v2));
  * a February 2026 campaign used 30+ malicious skills ([arXiv 2605.28588](https://arxiv.org/html/2605.28588)).
* Anthropic's own plugin docs warn that a plugin "can execute arbitrary code on your machine with your user privileges" ([plugin security](https://code.claude.com/docs/en/plugins/security.md)).
* **Rule:** only install skills, plugins and MCP servers from Anthropic's official marketplace or ones you have read end-to-end. Never from Reels, Discord or "awesome-skills" lists.

**Guard-rails (67.10–67.12).** Claude must:

* never change Windows security settings;
* never delete outside the repo or the scratchpad;
* ask before pushing.

These are in the user rules and now the [playbook](../PLAYBOOK.md#guard-rails). Unfamiliar shell commands get explained in plain words before they run.

**Switching AI providers (67.13).** Code is public (GPL). Personal notes, settings, Instagram data and the competitor folder are **not** — don't paste them into other providers.

**Secrets in commits (67.14–67.15).**

* Claude could accidentally commit a secret. The `.gitignore` and a review of `git diff --cached` before each commit reduce that.
* Turn on **GitHub secret scanning and push protection**: free for public repos, in Settings › Code security. It needs your OK.

**Unrestricted permissions and autonomy (67.16–67.17) [Challenge].**

* Unrestricted permissions are **not** needed for good results. Bypass mode saves clicks but removes the last check.
* A middle ground: "Auto" or "Accept edits" mode, plus allow-rules for safe commands (build, test, git status/diff), plus **ask** rules for push, release and delete outside the repo.
* The ideal setup would be Claude Code in WSL2 with the sandbox, but WPF needs Windows to build and run, so on this project the hooks and permission rules are the practical defence.

## 68. Privacy indicators

**How detection works (68.01–68.05) [Measured].**

* WinOrbit reads Windows' **CapabilityAccessManager ConsentStore** (the same data as the Windows privacy icons), plus Core Audio recording sessions for the microphone.
* **Accurate for:** packaged and desktop apps that go through Windows' capability system.
* **Can miss:** apps that talk to drivers directly (some pro audio tools via ASIO). The ConsentStore records only last-used start/stop times, so very short uses can be missed between reads.
* **App names:** process names map to friendly names reliably. Services show as a system process.

**Speed, false alarms, Windows changes (68.06–68.09).**

* The indicator updates on registry change notifications, so it is near-instant.
* False positives: a stale "in use" entry after a crash, which clears when the stop time is written.
* False negatives: as above.
* The ConsentStore format is undocumented. A Windows change could break it; fail safe by hiding the indicator, and **never show "not in use" when unsure**.

**Honest limits (68.10–68.12) [Challenge].**

* WinOrbit's dot can give a **false sense of security**. Say plainly in the user guide: "WinOrbit shows what Windows reports. It cannot detect malware that bypasses Windows."
* The dot must also have a shape or label, not only a colour (orange for mic, green for camera, plus an icon).

---

## 69. Code signing, SmartScreen, reputation

**What being unsigned costs (69.01–69.05) [B: Microsoft Learn].**

* An unsigned exe gets a "Windows protected your PC" warning and is more likely to be flagged by Defender heuristics. That is the #1 trust problem rivals have too.
* **What signing proves:** the file is unmodified since the named publisher signed it.
* **What it does not prove:** that the software is safe or good.
* **EV certificates no longer bypass SmartScreen.** Microsoft removed that in 2024; reputation now builds per file and publisher for OV and EV alike ([SmartScreen reputation](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation)).

**Ways to get signed (69.06–69.08).**

| Option | Cost | Who can use it | Notes |
|---|---|---|---|
| **Microsoft Store (MSIX)** | **Free** for individual developers since Sept 2025 | Individuals worldwide | Microsoft signs the package. Store installs show **no SmartScreen warning**. WinOrbit already has an MSIX build and a `store.yml` workflow ([announcement](https://blogs.windows.com/windowsdeveloper/2025/09/10/free-developer-registration-for-individual-developers-on-microsoft-store/), [code signing options](https://learn.microsoft.com/windows/apps/package-and-deploy/code-signing-options)) |
| **SignPath Foundation** | Free for OSS | OSI-licensed public repo with automated builds and MFA on all accounts | The certificate names *SignPath Foundation* as publisher. A code-signing policy page with the required wording is needed (WinOrbit has `CODE_SIGNING_POLICY.md`; application pending) ([signpath.org](https://signpath.org/)) |
| **Azure Artifact Signing** (was Trusted Signing) | $9.99/month | **Individuals: USA and Canada only**; organisations in more countries | Not available to WinOrbit's owner as an individual ([Microsoft Learn](https://learn.microsoft.com/windows/apps/package-and-deploy/code-signing-options)) |
| OV certificate from a CA | about $200–400/year | Needs a verified adult legal identity and a hardware token or cloud HSM | Reputation still builds slowly |

* Identity rules: CA and Azure options require a government-ID-verified adult or registered organisation. SignPath Foundation verifies the **build pipeline**, not the person. Store individual accounts need Microsoft identity verification.

**Protecting and automating the signature (69.09–69.12).**

* With SignPath, signing happens in their service, triggered from GitHub Actions. No private key ever touches your PC, which is the safest model.
* Users verify with Properties › Digital Signatures, or `Get-AuthenticodeSignature`.

**Checksums and the SmartScreen instructions (69.13–69.14) [Challenge].**

* SHA-256 checksums **next to** the file prove nothing about authenticity: an attacker who replaces the file replaces the checksum too. They only catch corrupted downloads.
* Telling users to click "More info › Run anyway" teaches unsafe habits and loses some installs.

**How much signing would help, and when (69.15–69.16) [Inference].**

* Signing plus a Store listing is likely the **single biggest adoption improvement available**, bigger than any new feature.
* **Priority: before new features.** The cheapest path is to finish the Store submission (free, and signed by Microsoft) and keep the SignPath application going for the direct download.

## 70. Installer and portable builds

**Inno Setup (70.01).** It is reliable, small and per-user (no admin). Keep it for direct downloads.

**MSIX (70.02–70.03).**

* **Gains:** identity (notifications API, share targets), clean uninstall, Store auto-updates, Microsoft signing.
* **Limits:**
  * the virtualised `AppData` (writes are redirected per package, so settings paths differ);
  * some low-level Windows APIs behave differently;
  * start-up tasks need the `StartupTask` extension;
  * the agent hook path differs (already handled: `AgentSetup.HookExe` checks `AppPackage.Packaged`).

**Store, winget, Scoop, Chocolatey (70.04–70.06).**

* **Microsoft Store:** yes. It is the best trust signal available for free.
* **winget:** yes. A 2.0.0 manifest was submitted (PR to `microsoft/winget-pkgs`). Note that winget installs the **unsigned** Inno installer and SmartScreen doesn't apply through winget, but Defender still scans.
* **Scoop:** easy (one JSON manifest in a bucket). Chocolatey has a moderation process. Both are optional; do them only if users ask.

**Portable build (70.07).** Keep it. Power users and schools like it, and it costs little: the same files plus a `portable.txt` marker.

**Runtime and architecture (70.08–70.09).** WinOrbit is self-contained (it bundles .NET), so there's no runtime check needed. The cost is size: about 74 MB portable zip. An x64 build on ARM runs emulated.

**Failures, uninstall, start-up entries (70.10–70.13).**

* Inno has rollback on failure.
* Uninstall removes program files. Asking "Keep my settings?" on uninstall is good practice; settings in `%APPDATA%` are kept by default.
* Start-up entry: per-user `Run` key or the MSIX StartupTask, removed on uninstall.

**Admin, portable mode, recovery (70.14–70.16).**

* No admin needed: install to `%LOCALAPPDATA%\Programs` (already the case).
* **Portable mode on removable storage:** tolerate the drive letter changing (store relative paths); write settings next to the exe; never write to `%APPDATA%`.
* **Corrupt portable config:** same as §59.06.

**Is it worth maintaining all formats? (70.17) [Challenge].** Three formats (Inno, portable, MSIX) triple install testing. Make **MSIX/Store** the recommended path, keep Inno for winget and people who avoid the Store, and keep portable as "advanced".

**A commercial-grade install (70.18).** It looks like this:

* a signed installer, about 10 MB;
* no prompts except "Install";
* the app opens after install with a 3-step welcome;
* uninstall leaves nothing behind except optional settings.

## 71. Updates and backward compatibility

**The update model (71.01–71.05) [Measured].**

* **Store builds** update through the Store.
* **Direct builds:** a manual check, plus an **opt-in** automatic check at most once a day, not during games (`Updates.cs`).
* Never install automatically without asking: download only after the user clicks, and run the installer only after consent.

**Failure handling (71.06–71.07).** GitHub API errors and rate limits (60 requests/hour unauthenticated per IP) should be handled silently: retry on the next scheduled day, and never nag.

**Channels and authenticity (71.08–71.10).**

* Stable releases are "Latest"; betas are GitHub pre-releases. WinOrbit only offers betas if the user opts into the beta channel.
* Once signed, the update check must verify that the downloaded installer's Authenticode signature matches WinOrbit's publisher before running it. Until then, compare the checksum fetched over HTTPS from the release.
* Rolling back a failed update means reinstalling the previous version. Keep the last 3 releases' installers on GitHub (they stay there).

**Settings migration (71.11–71.16) [Measured].**

* Settings models have safe defaults, and fixture tests load old files (AGENTS.md rule).
* Add a `SchemaVersion` field so future migrations are explicit steps.
* If a migration fails, load defaults, keep the original as `.bak`, and tell the user.
* Old "Glasswave" configs, deprecated themes and old desktop sets need the same fixture tests: one fixture per old format, forever.
* **Downgrades:** newer settings may contain unknown fields. `System.Text.Json` ignores unknown fields by default, so downgrades mostly work. Say "downgrades keep settings but lose newer options".

**How much history to keep (71.17–71.18) [Challenge].**

* Keep old settings files loading for **one major version back**, plus one-way migration from anything older. Keeping every historical format forever costs complexity.
* **Official guarantee:** "Settings from the previous major version always load. Desktop sets and themes always import."

## 72. Git, GitHub Actions, source control

**The current workflow (72.01) [Measured].**

* 105 commits on `main`.
* Feature work on branches (`liquid-glass`, `dotnet10`).
* **Risk:** today's branch has 51 changed files and about 2,400 lines **uncommitted**, about two weeks of work in one unsaved state. One bad command or disk failure loses it.
* **Commit in small, working steps.** Each feature (palettes, game bar, notifications…) is its own commit.

**Branches, protection, pull requests (72.02–72.04).**

* AI work always happens on a branch.
* Protect `main`: require CI to pass, no force-push.
* Pull requests even when working solo, because they give CI, a diff view, `/code-review` and an easy revert.

**Commits and reverts (72.05–72.09).**

* One logical change per commit, message "what and why".
* Unrelated changes go in separate commits.
* Revert with `git revert <sha>` (keeps history).
* Concurrent AI sessions: worktrees (§5.13); merge one at a time.
* Every commit should build. CI checks the branch tip; that is acceptable.

**What CI should check (72.10–72.13) [Measured: `ci.yml` builds and tests on `windows-latest`].** Add:

* a privacy URL allow-list check;
* the "no `HttpClient` outside `Network.cs`" test;
* `dotnet list package --vulnerable`;
* a start-up smoke run (`--startup`, then `--quit` after 15 s);
* the format check.

GitHub's Windows runners can build and run WPF, including headless start-up. They can't judge GPU or rendering quality.

**Actions and permissions (72.14–72.15).**

* Workflows use `actions/checkout@v7` and similar **by tag**. Pin third-party actions (`softprops/action-gh-release`) to a **commit SHA**, since a compromised tag can inject code into releases.
* Use the minimal `permissions:` per job (already set).

**Reproducible, pinned builds (72.16–72.17).**

* Add a `global.json` pinning the .NET SDK version, for reproducible builds.
* `Deterministic` builds are the default in .NET SDK projects.
* `ContinuousIntegrationBuild=true` in CI makes paths deterministic.

**Is the release trigger too loose? (72.18–72.19) [Challenge].**

* "Changing VERSION on `main` publishes a release" is convenient but **too permissive** for a project with users. A single accidental push becomes a public release.
* **Recommendation:** release only from a pushed `v*` tag, created deliberately, with a GitHub "environment" that requires your approval click before the publish job runs. That is free on public repos.

**Mistakes a non-programmer might miss (72.20).**

* Committing secrets or personal files.
* Committing `artifacts/` (build output).
* Huge binary files in history.
* A force-push wiping work.
* Line-ending churn (git warns about LF → CRLF on many files — add a `.gitattributes`).
* Forgetting that a public repo's history keeps everything ever committed.
