# Part I: AI, vibe coding and software development

Answers to topics 1–11. Labels and sources are explained in [README.md](README.md). The Claude facts were checked against the official docs on 10 Dec 2026; the links are inline.

---

## 1. The basic strategy

**Can someone with no programming knowledge build software that competes commercially? (1.01) [Inference, with evidence from this repo].**

* **Yes for the build; not yet for the proof.** WinOrbit is about 37,000 lines, 833 passing test cases, CI, an installer, MSIX packaging and 2 releases. By line count and features it is in the range of a small commercial app.
* What makes software *compete* is the things around the code:
  * reliability on hardware you don't own;
  * signing and distribution;
  * support;
  * honest claims.

  Those are management and verification jobs, and you can do them without writing code.

**Is AI alone enough? (1.02, 1.06) [Challenge].**

* AI alone writes the code. AI alone **does not**:
  * test on a laptop it doesn't have;
  * decide what the product is;
  * notice that something "feels off" unless it is shown;
  * guarantee its own claims.
* It can play many roles of a team (architect, implementer, reviewer, tester-of-logic), but **the same model reviewing its own work is not independent** (§7.14).

**Do you need Visual Studio, VS Code or Rider? (1.03–1.04) [Inference].**

* **Not for writing code.** Claude edits files and builds with `dotnet`.
* A free IDE is useful for three things, which Claude can mostly do from the command line:
  * Seeing diffs nicely — the Claude desktop app already has a diff view.
  * Visual Studio's **Live Visual Tree**, to inspect a running WPF window. Useful occasionally.
  * Profilers — `dotnet-trace`, `dotnet-counters` and WPR give Claude the same data as text.
* **Best setup for you:** the Claude desktop app (diff view, browser pane, computer use) + Git + the .NET SDK + the free measurement tools in the [playbook](../PLAYBOOK.md#tools). Install Visual Studio Community only if you want to watch the visual tree yourself.

**Hobby code vs professional code (1.05, 1.18–1.20).** What separates them is not the code. It's:

* **requirements written before building;**
* **tests that challenge the code;**
* **review by someone else;**
* **measured performance;**
* **release gates;**
* **compatibility testing;**
* **documented decisions.**

AI can reproduce all of these except real-hardware testing and real independence. A working app **doesn't** prove good engineering — it proves it works on your PC today (1.20).

**Is vibe coding sustainable? (1.07–1.11) [C: METR 2025, GitClear 2025/26].**

* **Speed is not guaranteed.** In METR's randomised trial, experienced developers using AI took **19 % longer** on their own mature repos, while believing they were 20 % faster ([METR](https://metr.org/blog/2025-07-10-early-2025-ai-experienced-os-dev-study/)). Early-2025 tools, expert developers — but the gap between feeling and measurement is the lesson.
* **Duplication grows.** GitClear's code analysis found copy-pasted and duplicated code rising sharply in the AI era, and moved (refactored) code falling ([GitClear](https://www.gitclear.com/ai_assistant_code_quality_2025_research)). That is the vendor's own data, so treat it as directional.
* **So:** vibe coding is sustainable **only with the engineering habits** (tests, reviews, small commits, docs, refactoring passes). Without them it is a prototyping method that piles up debt.
* **Where it breaks down (1.08–1.10):**
  * once one change touches many files;
  * once old decisions are forgotten.

  WinOrbit is at about 37k lines, where this starts to matter. The defences are: an architecture doc, decision records, AGENTS.md rules, tests that encode decisions, and Claude reading the docs first.
* **Hundreds of thousands of lines? (1.09)** Yes, with good structure and docs. Claude doesn't read it all; it reads the map plus the relevant files.

**What stays with you (1.12–1.16).**

* **Your role (1.12):** what the product is, what's good enough, priorities, approvals (push, release, publish), real-world testing, and saying no.
* **What you're doing (1.13):** directing development. That's a real job, called product owner or technical director. It becomes "only requesting features" when nothing is verified.
* **When the AI gets stuck (1.14):**
  * stop;
  * have it write down what failed;
  * start fresh with a different approach or model;
  * or decide the feature isn't worth it.
* **Checking decisions you can't read (1.15–1.16):**
  * Ask for options with trade-offs in plain words.
  * Ask for evidence: test output, screenshots, numbers.
  * Get a second opinion from a fresh session or model.
  * Watch for warning signs: growing special cases, "temporary" workarounds, files over ~1,000 lines, fixes that break other things.

**Will this method last five years? (1.17) [Challenge].** Only if:

* the work is committed and documented;
* the docs explain *why*;
* tests catch regressions;
* the code stays plain, mainstream C# that any developer or AI can continue.

## 2. Sonnet 5.5 vs Opus 5.5

**What Anthropic says about each model (2.01, 2.05–2.06) [B: [models overview](https://platform.claude.com/docs/en/models/overview.md)].**

| Model | Anthropic's description | Context | Max output | Price (per million tokens, in/out) |
|---|---|---|---|---|
| **Fable 5.2** | "for demanding reasoning and long-horizon agentic work, or when your evals on Opus 5.5 at higher effort still fall short" | 1M | 128K | $8 / $40 |
| **Opus 5.5** | "for long-running agentic coding and knowledge work"; Anthropic's recommended starting point | 1M | 128K | $4 / $20 |
| **Sonnet 5.5** | "the best combination of speed and intelligence", "built for everyday coding, agent, and enterprise workloads" | 1M | 128K | $2 / $10 |
| **Haiku 5.5** | high-volume, latency-sensitive tasks | 1M | 128K | from $0.10 / $0.50 |

**How much better, in percent? (2.02, 2.29–2.32, 87.02–87.06) [B + Challenge].**

* Anthropic publishes **no head-to-head numbers between Opus 5.5 and Sonnet 5.5**.
* The Opus 5.5 announcement compares it to Fable 5.1, Opus 5 and OpenAI models (e.g. Terminal-Bench 4.0: 66.4 % at max effort). The Sonnet 5.5 page publishes no benchmark numbers.
* So **any percentage you were given earlier ("95.6 % vs 86.5 %") was a subjective estimate with false precision**, not a measurement.
* Benchmarks are vendor-run, mostly on web and backend tasks, possibly contaminated (87.13). None of them measure native WPF development with a non-technical owner.

**Which model for this project? (2.03–2.04, 2.07–2.27) [Inference — no controlled evidence either way].**

* Following vague, non-technical instructions, inferring intent, long autonomous sessions, recovering from failures and pushing back on bad requests are where larger models are generally stronger. That is Anthropic's own positioning for Opus ("long-running agentic coding").
* For well-specified, small edits, Sonnet is usually as good, faster and uses fewer limits.
* There is **no evidence** that either model is better at WPF, XAML, shaders, threading or Windows APIs specifically. Hallucinated APIs and scope creep happen with both. The defence is process (build, test, review), not model choice.

**Practical rule:**

| Task | Model and effort |
|---|---|
| New features, design, debugging, anything vague, long sessions, reviews | **Opus 5.5, high effort** |
| Mechanical edits with clear instructions, doc updates, bulk renames, simple subagent searches | **Sonnet 5.5** (or Haiku for searches) |
| When Opus at high effort still fails a hard problem | Try **Fable 5.2** or Opus at xhigh/max |

**Is Opus really better here, and what would change the answer? (2.28, 2.33–2.37, 87.15–87.16) — run your own test.**

* Pick 4 real WinOrbit tasks: a bug, a small feature, a visual tweak and a refactor. For each:
  1. Create two worktrees from the same commit.
  2. Give the identical prompt to Sonnet 5.5 (high) and Opus 5.5 (high).
  3. Don't watch; let each finish.
* **Judge them without reading code:**
  * tests pass;
  * build warnings;
  * the diff size (smaller is usually better for equal results);
  * `/code-review` findings (run by a third session);
  * a screenshot comparison (blind: have someone else name them A and B);
  * time to done;
  * how many times you had to intervene.
* Repeat twice, because models vary between runs.
* **Overturning the Opus default (87.16):** if Sonnet matches Opus on ≥ 3 of 4 tasks across both runs, switch routine work to Sonnet. A different provider's model might win specific tasks (2.37); the same test works for any model.

## 3. Reasoning effort

**What effort is (3.01–3.02) [B: [effort docs](https://platform.claude.com/docs/en/build-with-claude/effort.md), [Claude Code model config](https://code.claude.com/docs/en/model-config.md)].**

* Effort levels are `low`, `medium`, `high`, `xhigh`, `max`. Opus 5.5 and Sonnet 5.5 support all five.
* Opus 5.5 always thinks adaptively, and effort is the dial for how much.
* Claude Code's default is **medium**. The docs contradict each other slightly, so check `/effort` in your app.
* Setting it:
  * `/effort high` (saved);
  * `claude --effort high`;
  * `"effortLevel": "high"` in settings (accepts up to `xhigh`, not `max`);
  * `effort:` in skill or subagent frontmatter.

**Which level gives the fewest bugs? (3.03–3.08) [Inference].**

* There is no published "fewest defects" level.
* **Higher effort helps** on multi-step debugging, design and tricky concurrency.
* It does **not** help, and can **overcomplicate**, on simple edits.
* An AI can reason for a long time and still be wrong if it misread the problem. Better input beats more thinking.
* Sonnet at max vs Opus at high, or Opus at medium vs Sonnet at high: unknown. Test it with §2's method if it matters.

**Recommendation:**

| Situation | Effort |
|---|---|
| Normal WinOrbit work | **high** |
| Hard bugs, architecture, security reviews | **xhigh** (or **max**) |
| Mechanical work | **medium** |

**Context vs intelligence (3.09–3.11, 3.13) [B: [context docs](https://code.claude.com/docs/en/context-window.md)].**

* **Context quality matters more than model intelligence** for most failures seen in this project. The light-mode ink bug, for example, was found by *looking*, not by thinking harder.
* Long conversations dilute attention and get **compacted**. After compaction the conversation detail is summarised, but CLAUDE.md, auto memory, skill descriptions and recent files survive.
* **Start a fresh conversation:**
  * between unrelated tasks;
  * after about 2 failed attempts on the same problem;
  * when the summary has lost important details.
* **Is intelligence the bottleneck? (3.13) [Challenge].** No. The bottlenecks are verification on real hardware, clear acceptance criteria and finishing.

**Is more time always better? Can it be measured? (3.12, 3.14).** More time is not automatically better: past "high", gains fall and cost rises. Measure it with the §2 A/B method, comparing effort levels instead of models.

## 4. Automatic model selection

**Can Claude pick the model by itself? (4.01–4.05) [B: [model config](https://code.claude.com/docs/en/model-config.md)].**

* **Claude Code has no automatic routing by task difficulty.** The model changes only:
  * when you switch it (`/model`);
  * with the `opusplan` alias — Opus in plan mode, Sonnet for carrying out the plan;
  * on fallback when a model is overloaded;
  * on a safety-flag switch.
* The main model can **delegate to subagents pinned to a model** (`model: sonnet` or `haiku` in the subagent's frontmatter, with its own `effort:`).
* "Escalate to Opus when Sonnet struggles" isn't automatic. A coordinator can only escalate if told to, through instructions or a workflow.

**Is routing worth it? (4.06–4.11, 4.16) [Challenge].**

* A weaker coordinator often doesn't notice that a problem is beyond it — that's the core weakness of routing.
* For one person's project, **Opus as the main model, with cheap subagents for searches**, is simpler and safer than multi-model routing.
* `opusplan` is a sensible middle ground if limits are tight: Opus plans, Sonnet types.

**Failures and disagreements (4.12–4.14).**

* **Model unavailable:** set `fallbackModel` (e.g. Sonnet). It applies only when the main model is overloaded or unavailable, for one turn.
* **Conflicting agents:** the main session decides, and the user rules on product questions.
* **Testing routing:** compare outcomes on the same tasks (§2).

**Rules for WinOrbit (4.15):** see the table in §2.

## 5. Claude Code and its interfaces

**Is Claude Code the best tool, and does the interface matter? (5.01–5.03, 88.10–88.11) [Inference].**

* For a non-programmer on Windows, the **Claude desktop app** is the best fit: visual diffs, browser pane, computer use, Remote Control from your phone, and a task list.
* The CLI has the same engine. A few things are CLI-only, e.g. the `dontAsk` mode ([feature availability](https://code.claude.com/docs/en/feature-availability.md)).
* The interface doesn't change code quality; instructions and verification do.

**Does it have the tools for native Windows work? (5.04–5.10).**

* **Can do:** build, test, run, measure (PowerShell, `dotnet-trace`, WPR), capture its own windows (`PrintWindow`), and drive the app through **UI Automation**.
* **Visual Studio's debugger and profiler GUI:** not directly. It uses the command-line equivalents.
* **Seeing the real app:** yes, via screenshots of WinOrbit's windows. **Computer use** on Windows works in the desktop app (Settings › Capabilities) ([desktop docs](https://code.claude.com/docs/en/desktop.md)), but the project rule is to drive WinOrbit through UI Automation instead of your mouse.
* **Animations at real speed:** only with frame-capture tools (the 19 Nov island capture tool). Screenshots are stills.
* **GPU timing:** via PresentMon and WPR as text output.
* **The full build-run-inspect-fix loop:** yes. It ran in December (palette and game-bar tests).

**Where you're still needed (5.11).**

* Judging feel and taste.
* Real hardware (laptops, monitors).
* Accounts and sign-ins.
* Approvals.
* Anything on your phone or other devices.

**Parallel sessions (5.12–5.13).** Safe with **worktrees**: each session gets its own branch and folder, `claude --worktree name`, or the desktop app's worktree option ([worktrees](https://code.claude.com/docs/en/worktrees.md)). Two sessions must never edit the same files in the same folder.

**Permissions and auditing (5.14–5.16).**

* Unrestricted access saves clicks but removes the last safety check.
* **Always ask before:** push, release, publish, deleting outside the repo, changing Windows settings, installing system-wide software.
* Audit and undo with git: every change is a diff, and commits make it reversible. That's another reason to commit often.

**Dependence on Anthropic (5.17) [Challenge].** WinOrbit itself doesn't depend on Anthropic. The *workflow* does. Mitigation: plain C#, docs that explain decisions, tests, AGENTS.md (a cross-tool standard that other agents read too).

## 6. IDEs and tools

**IDEs (6.01–6.09, 88.01–88.08) [Inference].**

* With AI writing the code, an IDE is mainly a **viewer**.
* **Visual Studio 2026 Community** (free, `Microsoft.VisualStudio.Community`, version 18.x) has the best WPF tools: XAML Live Preview, Live Visual Tree, memory and CPU profilers.
* **Rider** (free for non-commercial use) is similar. **VS Code** lacks WPF designers.
* Claude can't drive these GUIs, but it **can read their exported reports**.
* **Verdict:** optional. Install Visual Studio Community only if you want to look at the live visual tree or profiler graphs yourself. Installing it does **not** make Claude's code better (88.04).

**Design and animation tools (6.10–6.11, 88.09).**

* Figma, Rive, After Effects and Lottie: **not needed**. Screenshots of references plus written acceptance criteria work.
* Figma helps if you want to sketch layouts yourself; the free tier is enough.

**Shaders (6.12).** The DirectX shader compiler (`fxc`, from the Windows SDK, already used via `tools/compile-shader.ps1`).

**Measurement tools (6.13–6.14) — free and recommended.**

| Tool | What it shows | Can Claude use it? |
|---|---|---|
| **PresentMon** (Intel, `Intel.PresentMon` / `Intel.PresentMon.Console`) | Per-process frame timing, presents, GPU busy | Yes, the console version, as CSV |
| **Windows Performance Recorder + Analyzer** (WPR is built into Windows 11; WPA from the Store) | CPU sampling, wake-ups, GPU queues, DWM | Records yes; WPA analysis mostly by you, or as exported tables |
| **GPUView** | Deep GPU scheduling | Rarely needed |
| **Process Explorer** (Sysinternals) | Private bytes, working set, GPU memory, threads, handles | You read it; Claude can use `Get-Process` |
| **Process Monitor** | File and registry access | Debugging only |
| **TCPView** | Live network connections per process | Verifying zero-network claims |
| **Accessibility Insights for Windows** | Automated accessibility checks | You run it; Claude fixes the findings |
| **dotnet-counters / dotnet-trace / dotnet-gcdump** | .NET runtime counters, CPU traces, heap snapshots | Yes, command-line |

**Unnecessary tools, adding more, budget vs minimum (6.15–6.18).**

* **Unnecessary:** WinAppDriver (unmaintained), Figma/After Effects (unless you want them), paid profilers, extra AI coding tools.
* More tools ≠ better results. Each must answer a specific question.
* **No-budget setup:** + a laptop with an Intel iGPU, a second monitor at a different DPI, and a touch device — hardware beats software here.
* **Minimum setup:** the Claude app + Git + .NET SDK + PresentMon + Sysinternals. That's it.

## 7. Agents, subagents, "engineering teams"

**Can Claude act as a whole team, and what does each role do? (7.01–7.07).** Roles can be described as subagents (`.claude/agents/*.md`) or skills:

* **Architect:** keeps boundaries and decision records.
* **Implementer:** writes code to the acceptance criteria.
* **Designer:** screenshots, tokens, critique.
* **Performance:** baselines and budgets.
* **QA:** tests and edge cases.
* **Security:** threat model and review.

**Separation and independence (7.08–7.09, 7.14–7.15) [Challenge].**

* The writer and the reviewer should be **different sessions**, ideally a different model. Multiple agents from the same model share its blind spots, so they are **not** independent verification.
* A single strong model plus a fresh-context review often beats an elaborate team.
* A different provider (7.09) gives the most independence, but costs setup and privacy care (§67.13).

**How agents coordinate (7.10–7.13, 7.16–7.17).**

* Agents share decisions through files: decision records in `docs/`, task notes.
* To avoid duplicated or conflicting work: one owner per file set; worktrees for parallel work.
* Multiple agents help with **broad searches, independent reviews, and parallel independent features**. They don't help with tightly connected changes.
* Disagreements: the main session decides on technical questions, and you decide on product questions.
* Agents can spot missing requirements if asked "what would a user try that isn't covered?"

**Evaluation, team size, motivation (7.18–7.20).**

* Judge an agent setup the same way as models: outcomes on fixed tasks.
* **How many agents WinOrbit needs: one main session, plus `/code-review` in a fresh session, plus occasional search subagents.**
* Agent teams sound impressive (7.20). Use them when a task actually splits into independent parts.

## 8. Skills, prompts, project instructions

**What a skill is (8.01–8.02) [B: [skills docs](https://code.claude.com/docs/en/skills.md)].**

* A skill is a folder with `SKILL.md`: frontmatter (`name`, `description`, optional `when_to_use`, `paths`, `model`, `effort`, `allowed-tools`) plus instructions.
* Claude sees only the description (up to about 1,500 characters) until the skill is invoked; then the full body loads.
* Locations: `.claude/skills/` (project, shared through git), `~/.claude/skills/` (personal) or plugins.

**What goes where (8.03–8.06) [B: [memory docs](https://code.claude.com/docs/en/memory.md)].**

| File | Loaded | Put here |
|---|---|---|
| `CLAUDE.md` → imports `AGENTS.md` | Every session | Short, always-true rules and commands (**under about 200 lines** — longer files reduce adherence) |
| `.claude/rules/*.md` with `paths:` | Only when matching files are touched | Area-specific rules (e.g. Island rules for `src/WinOrbit/Island/**`) |
| Skills | On demand | Procedures: verify, measure, release, UI check |
| `docs/` (ARCHITECTURE, DEVELOPER-GUIDE, PLAYBOOK, these answers) | When read | Explanations and decisions |
| Auto memory | Every session (first 200 lines) | Facts about you and the project's state |

* Architecture docs explain *why*; AI instructions say *what to do*. Keep them separate (8.05).
* The design system goes in a `DESIGN-SYSTEM.md` with tokens, plus a skill that applies it (8.06).

**Loading only when relevant, avoiding conflicts (8.07–8.09).**

* Skills load on relevance by description, and `paths:` limits rules to file areas.
* **Conflicts:** keep one source per rule. The playbook links to AGENTS.md rather than repeating it.
* WinOrbit skills now in the repo (see the [playbook](../PLAYBOOK.md#skills)): `winorbit-verify`, `winorbit-measure`, `winorbit-ui-check`, `winorbit-release-check`.

**Learning from past work (8.10–8.13) [Challenge].**

* Auto memory already stores lessons (e.g. "back up the themes folder in tests").
* Automatically saving lessons **can** preserve wrong conclusions. Each lesson should name its evidence, and memories should be reviewed occasionally (`/memory`; the consolidate-memory skill).

**Is the earlier "Product Design" skill good enough? (8.14–8.16, 89.x) [Challenge].**

* The ChatGPT-made `SKILL.md` and `RESEARCH.md` are **not in this repo**, so they couldn't be checked.
* One combined skill with research, design and engineering mixed together is too broad. Skills work best when they do one job with checkable steps.
* The five Music Mode presets in it were not chosen from evidence (§32).
* **Test a skill:** run the same 3 tasks with the skill on and off in fresh sessions and compare outcomes ([skills docs](https://code.claude.com/docs/en/skills.md) recommend exactly this).

**Community skills (8.17–8.23) [B + C].**

* Most community skills (ECC, frontend-design, UI/UX Pro Max, theme-factory) are **web-focused**. Their colour and typography advice transfers to WPF; their code doesn't.
* Browser-testing skills don't apply to desktop. FlaUI and UI Automation are the desktop equivalent.
* **Hundreds of skills is counterproductive** (8.21): every description costs context, and they conflict.
* **Security:** see §67. Research found malicious skills in public registries. Read every file of a third-party skill (`SKILL.md`, scripts, hooks, `.mcp.json`) before installing, and prefer Anthropic's official marketplace.

**Long prompts or short? (8.24) [Challenge].** Short, measurable requirements beat long, elaborate prompts. "Contrast ≥ 4.5:1 in both modes, screenshot both" beats a paragraph about "premium".

## 9. Context and efficiency

**How much context Claude needs (9.01–9.03).** The map (AGENTS.md → DEVELOPER-GUIDE) plus the files of the area being changed. **Never** the whole repository — that dilutes attention and costs usage. Whole-repo reads are for audits only, done by subagents that report back summaries.

**Compaction and context commands (9.04–9.07) [B: [context docs](https://code.claude.com/docs/en/context-window.md)].**

* `/context` shows what's loaded.
* `/compact <focus>` summarises while keeping what you name.
* `/clear` starts fresh but keeps project memory.
* **Lost on compaction:** conversation detail, path-scoped rules and nested CLAUDE.md files (they reload when the files are touched again).
* **Kept:** CLAUDE.md, auto memory, skill descriptions, plans, recent files.
* So: write important decisions into files, not just chat.

**Keeping knowledge current (9.08–9.13).**

* Date every doc and research file. Newer decisions supersede older ones; say so explicitly in the doc ("Superseded by…").
* Claude detects outdated context by checking a claim against the code before relying on it (the memory rules already require this).
* **Knowledge base layout:**
  * `AGENTS.md` (rules);
  * `docs/ARCHITECTURE.md` (why);
  * `docs/DEVELOPER-GUIDE.md` (how);
  * `docs/PLAYBOOK.md` (process);
  * `docs/research/` (evidence);
  * `docs/TEST-REPORT.md` (measurements).
* Repository search (`Grep`) is fast and exact; no extra indexing is needed at this size.
* **Between releases, keep:** the release notes, test report and decisions. Not chat logs.

**Large context ≠ memory (9.14) [Challenge].** A 1M-token context is not long-term understanding. Only files persist.

**Moving between ChatGPT and Claude, and tools like CapsuleHub (9.15–9.16).**

* Transfer conversations as a **written summary file** (decisions, constraints, open questions), not raw chat logs.
* Third-party "conversation transfer" services see everything you upload. Don't use them for private project info (personal data, notes, unreleased plans).

## 10. Prompting as a non-technical product owner

**Turning feelings into requirements (10.01–10.04).**

* Show, don't describe: a screenshot or reel timestamp plus "I like *this part*".
* Claude's job is to translate words like "premium", "smooth" or "clean" into **measurable criteria**, and to confirm them with you. For example:
  * "smooth" = ≥ 95 % frames on time, ≤ 2 % overshoot;
  * "clean" = ≤ 2 font weights, grid-aligned, ≤ 2 depth effects.
* **"Something feels off":** Claude first takes screenshots, lists 3–5 candidate causes (spacing, contrast, motion timing, alignment), and shows variants **before** changing code.

**Building a picture of your taste (10.05–10.08).**

* Requirements vs casual ideas: if you say "maybe" or "what if", Claude treats it as an idea to discuss, not an order.
* Screenshots work well for design taste. Keep a `docs/taste/` folder of "yes" and "no" examples with one line each — better than any adjective.
* Claude can learn your taste over time through memory (`design-bar-not-generic` already records it).
* Contradictory requests across sessions: Claude points out the conflict and asks; the newer decision wins once confirmed.

**Choosing, pushing back, trade-offs (10.09–10.13).**

* Claude should **recommend one option** and mention at most one alternative. A list of five options is a failure to decide.
* It should question your requirement when it conflicts with a principle (privacy, performance, security) or the evidence.
* When effects and performance conflict: show both numbers and let you choose, with its recommendation.
* To stop vague instructions being taken too literally, Claude restates the goal in one line before starting larger work.
* To find requirements you forgot, use the "what would a user try?" checklist (edges, themes, DPI, Reduced Motion, multi-monitor, Windows 10).

**Acceptance criteria (10.14).** Yes, always, for anything bigger than a small edit. See the [playbook template](../PLAYBOOK.md#task-template).

**Handing over control, honesty prompts, uncertainty (10.15–10.19) [Challenge].**

* **"You know better, do whatever is necessary" (10.15):** fine for *how*; risky for *what*. Keep approval over product direction, public actions and anything irreversible.
* **"Be brutally honest" and "don't hallucinate" (10.16–10.17):** they slightly help tone. They do **not** reliably prevent mistakes. What works: asking for **sources and evidence**, and checking them.
* **Uncertainty (10.18):** Claude should say "verified / likely / unknown" in one word per claim. The labels in this research are the template.
* **Agreeing just because you suggested it (10.19):** ask "what's the strongest argument against this?" before approving big ideas.

**A permanent instruction setup (10.20).**

* AGENTS.md (rules) + the playbook (process) + skills (procedures) + memory (your preferences).
* Short, factual, with evidence requirements built in. That is what this commit sets up.

## 11. Learning enough to direct well

**Minimum knowledge and the best return on it (11.01–11.03, 11.13) [Inference].**

* You don't need C# syntax. You need **concepts**, roughly 20 % of a programmer's knowledge:
  * what a process and a thread are;
  * the UI thread and why it must not block;
  * memory types (working set vs private bytes);
  * what an API, a dependency and a breaking change are;
  * how to read a diff;
  * what a test proves;
  * how git branches and commits work;
  * basic security (untrusted input, secrets).
* **Avoiding learning entirely (11.02) [Challenge]** is rational for speed, but risky for judgement. A little knowledge makes your reviews and decisions much better.

**What to learn (11.04–11.10).**

* **WPF basics:** what XAML is, the visual tree, resources and styles, binding. One hour of reading.
* **Windows:** DPI scaling, multi-monitor, DWM, the media session, notifications, permissions.
* **Hardware:** CPU vs GPU vs RAM, why idle wake-ups matter on laptops.
* **Diffs:** red = removed, green = added. Look for deleted checks, big deletions, new files you didn't expect.
* **Suspicious AI code:**
  * empty `catch {}`;
  * "temporary" or "hack" comments;
  * magic numbers;
  * copy-pasted blocks;
  * new files duplicating old ones;
  * functions over ~80 lines.

**Learning through WinOrbit (11.11–11.12).** Yes — the best way. Ask Claude to explain one subsystem per week using the Feynman method: it explains, you explain it back in your own words, and it corrects you.

**Checking progress and pace (11.14–11.16).**

* **Measuring it:** can you predict what a diff does before reading Claude's summary? Can you spot a risky change?
* **Learning, not replacing (11.15):** use AI to *accelerate* learning, not *replace* it.
* **Realistic progress:**
  * **1 month:** read diffs and test output confidently.
  * **6 months:** catch architectural smells and write good acceptance criteria.
  * **1 year:** make small fixes yourself, and judge AI work like a junior tech lead.
