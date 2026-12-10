# Parts XVIII–XXI: questioning earlier answers, a first codebase audit, governing questions, the ultimate standard

Answers to topics 87–100. Labels and sources are explained in [README.md](README.md).

---

## 87. Is Opus 5.5 really the right choice?

These are answered in [01 §2–§4](01-ai-development.md#2-sonnet-55-vs-opus-55). In short:

* **No measured evidence supports "Opus for everything"** (87.01).
* The earlier suitability scores (95.6 % vs 86.5 %) were **subjective and falsely precise** (87.04–87.06). They should not be repeated.
* Anthropic publishes **no Opus 5.5 vs Sonnet 5.5 comparison**. Its Opus 5.5 benchmarks compare against other models. There is also a minor inconsistency in the announcement about which effort level was used (87.02–87.03, 87.12).
* Sonnet could win on small, well-specified tasks (87.08, 87.10). Opus can over-engineer when instructions are loose (87.09).
* **What would change the default (87.16):** the A/B test in [01 §2](01-ai-development.md#2-sonnet-55-vs-opus-55), with Sonnet matching Opus on ≥ 3 of 4 real tasks across two runs.
* **Until then:** Opus 5.5 at high effort for open-ended work, and Sonnet for mechanical work. That is a reasonable default, not a proven optimum.

## 88. Is the recommended development environment right?

Answered in [01 §6](01-ai-development.md#6-ides-and-tools).

* **Visual Studio is optional, not "the best IDE for your workflow"** (88.01–88.04): you would rarely use its debugger, and installing it doesn't change Claude's output.
* **Command-line profiling gives Claude the same data** (88.05).
* VS Code is enough for reading (88.07). Rider is a fine alternative (88.06).
* No design software is required (88.09).
* Install tools only to answer a specific question (88.12).

## 89. Is the generated "WinOrbit Product Design" skill good?

The skill made in ChatGPT is **not in this repository**, so it couldn't be inspected (89.01–89.13). The general judgement:

* **One combined skill is the wrong shape (89.01–89.03).** Research, design and engineering are separate jobs with separate triggers. This commit adds small, single-purpose project skills instead (see the [playbook](../PLAYBOOK.md#skills)).
* **The five presets (89.04–89.05)** sound good but weren't tested (§32).
* **Authority and limits (89.06–89.09):** a good skill gives Claude the authority to challenge you, says exactly when to ask (product direction, public actions, principle conflicts), and says when *not* to build (the feature admission test, §19).
* **Performance, security, architecture (89.10–89.11):** these belong in AGENTS.md and the playbook (always loaded or linked), not in a design skill.
* **Checkable requirements (89.12):** only measurable requirements are checkable. "Premium" isn't. "Contrast ≥ 4.5:1, ≤ 2 depth effects" is.
* **Conflicts (89.13):** a skill that repeats AGENTS.md rules will drift out of sync, so link instead of copying.
* **Testing and evolving it (89.14–89.15):** test with and without the skill on 3 tasks in fresh sessions. Change skills only when a measured outcome shows a problem, not automatically after every session.

## 90. Is the WinOrbit strategy coherent?

**"Premium, light, feature-packed and free" (90.01).** Coherent **only with a priority order**. Without one, every conflict gets decided by whatever was seen last. Proposed order (your decision):

1. **Safety and privacy.** No injection or admin rights, no network by default, no telemetry.
2. **Reliability.** No crashes or data loss; works on common hardware.
3. **Not getting in the way.** No focus stealing; hidden in games; zero cost when off.
4. **Looks and feel.** The brand.
5. **Lightness.** Within budgets.
6. **Feature breadth.**

**How conflicts resolve (90.02–90.13), using that order.**

| Conflict | Resolution |
|---|---|
| Premium graphics vs efficiency (90.02) | Looks win **within the budget**; over budget, make it optional or adaptive |
| Customisation vs consistency (90.03) | Customise materials and colours, not structure; the contrast floor is non-negotiable |
| Minimalism vs completeness (90.04) | Minimal by default; depth behind "More" |
| Privacy vs online features (90.05) | Privacy wins; online features are opt-in and listed |
| Backward compatibility vs architecture (90.06) | One major version of compatibility; migrate, don't freeze |
| User requests vs identity (90.07) | Identity wins; say no kindly with the principle |
| Speed vs reliability (90.08) | Reliability wins; betas absorb speed |
| Accessibility vs effects (90.09) | Accessibility wins; effects get an off switch |
| Weak hardware vs high-end visuals (90.10) | Tiers: Low/Medium/High chosen automatically |
| Openness vs brand control (90.11) | Code is open; the name and logo are yours (trademark use) |
| Zero dependencies vs risk (90.12) | Exceptions allowed for test-only packages, or where hand-rolling is riskier, with your OK |
| Originality vs complexity (90.13) | Start from established patterns; be original where users notice (motion, material) |

**Fixed principles vs flexible ones (90.14–90.16).**

* **Non-negotiable:**
  * no injection, hooks into other processes, or admin rights;
  * no network by default;
  * no telemetry;
  * never pretend to be signed or tested.
* **Exceptions allowed with justification:** zero dependencies (test-only), the island-only scope (e.g. a capture tool), single-instance UI decisions.
* **Resolving conflicts (90.16):** apply the order above, write the decision in `docs/DECISIONS.md` (one line: date, conflict, choice, why), and don't re-argue it without new evidence.

---

## 91. Code quality audit (first pass)

*A first automated pass on 10 Dec 2026. Numbers come from grep counts; a full review is the next step: run `/code-review` per area.*

**Size (91.01–91.05).**

* About 37,100 lines of C# and XAML in 111 C# files.
* Essential vs redundant vs unused can't be measured by grep. Enable the .NET analysers' unused-member warnings (IDE0051/IDE0052) for one build and count them.

**Large files (91.06–91.07).**

* Over 1,000 lines: `Widgets/Widgets.cs` (1,510), `Island/IslandWindow.xaml.cs` (1,376), `Interop/Native.cs` (1,029, which is fine — it's a declarations file).
* Methods over about 80 lines: find them with a Roslyn-based metric run (Visual Studio's "Calculate Code Metrics", or the `dotnet-counters`-free option of a small script).

**Structure (91.08–91.10).**

* **Separation of concerns:** the island partial class mixes UI, state and some service calls. Settings pages build UI in C# (acceptable).
* **Duplication:** drawing code between widgets and island cards is likely duplicated. `/simplify` per folder will show it.
* **Fragile assumptions:**
  * the undocumented `IPolicyConfig`;
  * the Night-light `CloudStore` blob;
  * the consent-store format;
  * window-title parsing for classic players;
  * Claude Code session-file format (AI usage).

**Error handling (91.11–91.13).**

* Hard-coded numbers that should be tokens: margins and durations in UI files (§21/§24 tests).
* **89 empty `catch { }` blocks** (out of 345 catch sites). Some are right ("best effort, nothing to do"); many hide failures that should at least be logged once.
* **26 `async void` methods.** Each needs a try/catch inside, or it can crash the app.

**Modernity and unsupported APIs (91.14–91.15).**

* Practices are mostly modern: `[LibraryImport]`, nullable enabled, records, `System.Text.Json`.
* **Forced GC plus a working-set trim** at start-up is an outdated habit (§45.15).
* Unsupported/undocumented APIs: see 91.10.

**What to rewrite, refactor, leave alone (91.16–91.18).**

* **Rewrite:** nothing wholesale.
* **Refactor:** split `IslandWindow` state into small controllers; replace silent catches with "log once" helpers; shrink `Widgets.cs` into one file per widget family.
* **Leave alone:** `Interop/Native.cs` (deliberately central), the theme engine maths (well tested), the network gate.

**Documentation gaps (91.19–91.20).**

* Poorly documented decisions:
  * why live glass captures at the rates it does;
  * the mutex/single-instance protocol;
  * the pipe message format (document it for plugin authors).
* **Hardest code for a newcomer:** the island partial classes, live glass, the spring/shape system.

## 92. Technical debt audit

| Debt | Source | Risk | Action | When |
|---|---|---|---|---|
| ~2,400 uncommitted lines on one branch | Working style | **Immediate: data loss** | Commit in feature-sized pieces | Now |
| README/docs facts out of date (tests, RAM, updates) | Fast releases | Trust | Fix text | Now |
| 89 silent catches | AI habit of "make it not crash" | Hidden failures, hard debugging | Log-once helper, review each | 2.2 |
| 26 `async void` | Event-handler shortcuts | Crashes | Convert or wrap | 2.2 |
| Forced GC + working-set trim | Chasing a Task Manager number | Misleading metrics, pauses | Measure; drop the trim | 2.2 |
| Global `Hub` + giant island partial | Growth | Coupling; hard to test | Extract controllers gradually | When touching that area |
| Undocumented APIs (`IPolicyConfig`, Night light blob, ConsentStore) | Features without public APIs | Breaks after Windows updates | Fail-safe checks plus fallbacks | 2.2 |
| Hand-written ICS parser | Zero-package rule | Wrong recurrences | Test matrix (§53) | 2.2 |
| Release on VERSION push | Convenience | Accidental release | Tag + approval gate | Before the next release |
| Actions pinned by tag | Default | Supply chain | Pin third-party actions by SHA | Next CI touch |
| No hardware matrix | One PC | Unknown breakage | Beta testers, a VM | 2.1 beta |

**Questions about the debt (92.01–92.18).**

* **Where it came from (92.02–92.04):** some came from rushed work (December's 9 features in one week), some from AI habits (silent catches), and some from requirement changes (the island growing from a capsule to 20 partial files).
* **Old workarounds (92.11–92.12):** `RenderGuard`'s software fallback should log why it triggers; otherwise it hides a root cause forever.
* **Old flags and deprecated code (92.13–92.14):** search for settings that no UI shows, and for feature flags that are always true. Unknown until audited.
* **Paying it down (92.15–92.18):** do it incrementally, one area per session, with tests. A complete refactor carries a high risk of regressions for little user value. Measure debt by:
  * silent catches;
  * `async void` count;
  * files over 1,000 lines;
  * the number of undocumented APIs without a fallback.

  Development speed is **starting** to slow: island changes now touch many partial files.

## 93. Professional engineering standards

| Standard | Status [Measured / Inference] |
|---|---|
| Consistent C# conventions (93.01) | Mostly consistent (one author: the AI). Add `.editorconfig` plus `dotnet format --verify-no-changes` in CI |
| XAML conventions (93.02) | Mostly in `Controls.xaml`; UI built in C# elsewhere |
| Async practice (93.03) | Weak spots: `async void`, possible `.Result` calls |
| Unmanaged resources (93.04) | COM and D3D release paths need review |
| Nullable (93.05) | Enabled |
| Interfaces and boundaries (93.06–93.07) | Informal; enforce with architecture tests |
| Documentation (93.08–93.09) | Good (DEVELOPER-GUIDE, ARCHITECTURE, PRIVACY) — above average for solo projects |
| Errors and logs (93.10–93.11) | A local rotating log; make sure no private content is logged (§66.19) |
| Deterministic builds (93.12) | Default; add `global.json` |
| Versions documented (93.13) | .NET 10 in AGENTS.md |
| Supported Windows versions tested (93.14) | **No** (Windows 10 untested) |
| Known limits stated (93.15) | Partly (README testing table) |
| Binaries match source (93.16) | Built by GitHub Actions from tags (good); signing will prove it |
| Clean-environment build (93.17) | Likely (CI does it on a fresh runner) |
| Reproducible performance claims (93.18) | Partly (`tools/bench.ps1`), but the README figure isn't reproducible as stated |
| **Overall (93.19–93.20)** | **Close to a good open-source standard on process and docs; below the commercial standard on hardware testing, signing, accessibility and error handling** |

## 94. Patterns typical of AI-written code

| Question | Finding |
|---|---|
| Unnecessarily complicated code (94.01) | Not obviously over-abstracted; the risk is long files, not layers |
| Duplicate helpers (94.02) | Possible; run `/simplify` per folder |
| Inconsistent naming (94.03) | Low (one style throughout) |
| Misleading comments / docs promising unbuilt behaviour (94.04–94.05) | **Yes, in docs:** README test count, RAM, update checks. Check the comments in changed files during each review |
| Wrong Windows API assumptions (94.06) | Unknown until run on more hardware; the undocumented APIs are the highest risk |
| Broad catches hiding failures (94.07) | **Yes:** 89 empty catches |
| Tests shaped to fit the code (94.08) | Likely some; mutation testing will show it |
| Undocumented dependencies (94.09) | None (zero packages in the app) |
| Old workarounds kept (94.10) | Possibly (RenderGuard fallback, forced GC) |
| Security weaknesses (94.11) | None found in this pass. Pipe is current-user only with a size limit. Needs a rate limit and a `/security-review` |
| Optimising one thing while hurting another (94.12) | RAM trim vs pauses (§45.15) |
| Direction changes across sessions (94.13) | Memory and AGENTS.md reduce it |
| Fake "professional" abstractions (94.14) | Not observed |
| Removed features / silent behaviour changes / compatibility regressions (94.15–94.17) | Unknown; settings fixtures protect compatibility. Each review should diff the user guide against the behaviour |
| Can another model find what the first missed? (94.18) | Yes, partly; that's why `/code-review` runs in a fresh session |

---

## 95–98. The governing questions

These four lists (first-principles product questions, pre-implementation questions, post-implementation questions, and challenges to any AI answer) are turned into **short checklists** in the [playbook](../PLAYBOOK.md):

* **95** → the feature admission test and the task template.
* **96** → "Before you build" in the definition of done.
* **97** → the done report.
* **98** → "How to judge an answer".

They are kept short on purpose. A 30-item checklist doesn't get used; a 6-item one does. The full original lists stay in the question document for occasional deep reviews.

---

## 99. The ambition behind the project

*These are your questions to answer. Here is an honest outside view to react to, not a verdict.*

* **Why number one? (99.01–99.02):** WinOrbit already proves you can direct an AI to build something real. "Number one" adds a second, different goal: **people choosing it over alternatives**. That needs trust and distribution as much as code.
* **Which role? (99.03–99.04):** your current workflow trains you as a **product director / founder**: taste, decisions, verification. If you also want to be a developer, add the learning plan (§11).
* **Excellent but unpopular, or popular but fragile? (99.05–99.07):** in the long run a popular but fragile app burns out its maintainer through support. An excellent app that people can trust can grow slowly. The second is the safer path.
* **What you could keep running yourself (99.08–99.12):**
  * **Without AI tools tomorrow:** today you could maintain releases, docs, issues and testing, but not code changes. That's why plain code, docs and tests matter.
  * **A security issue:** SECURITY.md plus private advisories let people report it. `/security-review` and a fast patch release handle the fix.
  * **Thousands of users:** issue templates, an FAQ and safe mode are what make that responsible.
  * **A Windows update breaks things:** the fallbacks on undocumented APIs (§49) are what make recovery quick.
* **Would you change course? (99.13–99.17):** these are tests of openness. The rules here make them concrete. A better competitor means learning from them with a hands-on test. Users disliking your style means adjusting the default and keeping yours as a theme. A feature that measures as harmful gets removed. A different best model means you switch. A critical engineer's review gets weighed against the evidence.
* **Invisible work and next year (99.18–99.20):** the next year should be judged by **invisible work getting done**: signing, the hardware matrix, accessibility, reliability. Change strategy if, after the Store listing and a beta round, nobody keeps using it. That would mean the product, not the polish, needs rethinking.

## 100. The ultimate standard

**What each critic would say (100.01–100.15) [Inference].**

| Critic | Would say |
|---|---|
| Apple's design team | Too many effects at once; inconsistent spacing between pages; the island should do fewer things perfectly |
| Microsoft Windows engineers | Undocumented APIs (`IPolicyConfig`, CloudStore); topmost windows; respect Focus Assist and DND; package identity for notifications |
| A C# architect | Global `Hub`, giant partial class, silent catches, `async void` |
| A graphics engineer | Capture-based glass lags; prefer the iGPU; adaptive capture; test device loss |
| A performance engineer | Quote private bytes; drop the working-set trim; measure active states and wake-ups |
| A security engineer | Rate-limit the pipe; DPAPI for API keys; `.ics` expansion limits; pin Actions by SHA; signed releases |
| An accessibility specialist | Custom controls lack automation names; focus visibility on glass; flashing limits |
| A product designer | Too many settings; four identities; the first-run must show value in 5 s |
| A regular Windows user | "Windows protected your PC" scares them; RAM in Task Manager; one more tray app |
| A competitive gamer | Prove zero FPS impact with numbers |
| A laptop user | Battery impact unknown; brightness, hybrid GPU untested |
| A music fan | Word-level lyrics rarely available; label estimates honestly |
| An open-source maintainer | Commit often; protect `main`; release gates; contributor docs for the pipe format |

**What would make all of them recommend it (100.16).** WinOrbit becomes something each of them can recommend when it is:

* signed and in the Store;
* tested on at least 3 hardware classes;
* honest in every number;
* accessible;
* invisible when not wanted;
* beautiful by default.

**What would still be missing after every fix (100.17–100.19).**

* **Still missing (100.17):** the RAM floor of WPF (~100–150 MB private at best), no native ARM testing, the undocumented-API dependence, and one maintainer.
* **Questions not yet asked (100.18–100.19):**
  * What happens to users if you stop?
  * How does WinOrbit behave for someone using it in a language other than English?
  * What does a school or enterprise IT admin think when they see it?
  * How does WinOrbit coexist with Windows' own upcoming features (if Microsoft ships its own island-like surfaces, what's WinOrbit's reason to exist)?
  * What do kids/teens using it need from a safety standpoint (no accounts, no chat with strangers — already true)?

**Proof of brand-level quality (100.20).** All of these, with evidence published in the repo:

1. A signed release that installs with no warning.
2. A test report covering ≥ 3 hardware classes and Windows 10/11.
3. Published, reproducible benchmarks inside the stated budgets.
4. An accessibility check with zero critical findings.
5. Store rating ≥ 4.5 with 50+ ratings.
6. At least one independent review by someone you didn't ask.
7. A crash-free 7-day soak.
8. A blind 5-second test where people describe it as "polished".
