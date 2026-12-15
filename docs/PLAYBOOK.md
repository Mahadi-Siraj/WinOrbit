# WinOrbit playbook

How WinOrbit is built with Claude Code. It is short on purpose: every session should follow it, and the reasoning behind it is in [research/](research/README.md). Rules about the code itself are in [AGENTS.md](../AGENTS.md). If something here conflicts with AGENTS.md, AGENTS.md wins. Decisions already made, with their reasons, are in [DECISIONS.md](DECISIONS.md): check there before reopening one, and add a line when a new one is made.

## Priority order

When goals conflict, the higher item wins. This is from [research 08 §90](research/08-challenges-and-standards.md#90-is-the-winorbit-strategy-coherent).

1. **Safety and privacy:** no injection, no admin rights, no network by default, no telemetry.
2. **Reliability:** no crashes or data loss, and it works on common hardware.
3. **Not getting in the way:** no stolen focus, hidden in games, zero cost when switched off.
4. **Looks and feel.**
5. **Lightness:** stay within the budgets.
6. **Feature breadth.**

## What comes next

This is the owner's call. Change it here when it changes.

1. **Save and stabilise.**
   * ~~Commit the December work~~ (done 11 Dec 2026: three commits on `liquid-glass`, pushed as a branch).
   * Run `/code-review` in a fresh session.
   * ~~Fix the stale README facts~~ (done 11 Dec 2026: test count, private-memory figures, update-check wording, 2.1 features).
   * Run `/winorbit-verify` and `/winorbit-release-check`, then ship **2.1 as a beta**.
2. **Trust.**
   * Get the Microsoft Store listing live (free, and Microsoft signs it).
   * Keep the SignPath application going.
   * Make releases tag-only, with an approval step.
   * ~~Turn on GitHub secret scanning~~ (on, checked 11 Dec 2026).
3. **Reach.**
   * Test on a laptop, on multiple monitors with mixed DPI, and in a Windows 10 VM.
   * Recruit beta testers and fix what breaks.
4. **Foundations.**
   * Performance budgets plus a regression check.
   * An accessibility pass.
   * Safe mode.
   * Replace silent `catch {}` blocks with logging.
5. **Then new features**, each through the admission test below. **Taskbar-free mode** (the owner's next headline, 11 Dec 2026) comes first, then Music Mode presets. The full tick-box list is [FEATURES.md](FEATURES.md).

## Feature admission test

A feature gets built only if all six are true:

1. More than one user or source wants it, or it clearly strengthens the identity: *a Dynamic Island–style app that makes the desktop look designed, without costing performance or privacy*.
2. It costs **nothing** while it is switched off.
3. It has an on/off switch. Anything that goes online is off by default.
4. It works on all four island edges and every shape, and with Reduced Motion on.
5. Its decision logic can be unit-tested.
6. It doesn't duplicate something Windows already does well.

## Task template

Write this before starting anything bigger than a small edit, and paste it into the session.

```
Goal (one line, what the user sees):
Acceptance criteria (measurable):
  - ...
Must not change:
Evidence I want back: screenshots (dark + light, edges) / numbers / test output
Out of scope:
```

## Definition of done

**Before you build**, answer these:

* Is the requirement clear?
* What could this break?
* Does it pass the admission test?
* Is there a simpler way?

**Done** means **all** of the following:

* `dotnet build WinOrbit.sln` passes with no new warnings, and `dotnet test tests\WinOrbit.Tests` is green.
* New decision logic has unit tests, and a bug fix has a test that failed before the fix.
* For visual changes: screenshots of the real app in dark **and** light, on every affected edge or shape, with Reduced Motion checked. Use `tools\winshot.ps1`, which captures only WinOrbit windows.
* For anything that could cost performance: before and after numbers from `tools\bench.ps1`, quoting private bytes, not just working set.
* The user guide is updated for anything a user can see, and PRIVACY.md for anything that goes online.
* Real-machine tests back up and restore the user's data with `tools\user-data.ps1`.
* A **done report** in the final message:
  1. what changed and why;
  2. the commands run and their results;
  3. what was looked at, with images sent;
  4. what was measured;
  5. **what was not tested, and why**;
  6. how to undo it.

**Word rules for reports:**

* Say **ran**, **measured** or **looked at** only for things that actually happened.
* For things only read or guessed, say **inspected** or **expect**.
* Never call a placeholder finished, and never call a build signed.

## How to judge an answer

Use this on any AI answer, including this one.

* What is the evidence: measured, official docs, third-party, or guesswork?
* What is the strongest argument against it?
* What would show it is wrong, and has that been checked?
* Is it the simplest thing that works?
* Does it hold on hardware we don't have?

## Release gates

**Every release needs:**

* All tests green.
* A 10-minute smoke test on the installed build:
  * start the app;
  * the island on each edge;
  * media;
  * Control Centre;
  * light and dark;
  * every settings page;
  * quit.
* A 5-minute idle `bench.ps1` run within the budgets.
* Installs, upgrades and uninstalls cleanly.
* No open crash or data-loss issue.
* Experimental features off by default.
* Release notes saying what was tested, and on what.

**Extra steps by release type:**

* **Minor versions:** a beta first, and stable only after 7 quiet days.
* **Releases that touch parsing, the pipe, the network, capture or the clipboard:** `/security-review` first.
* **Publishing:** pushing to `main`, tagging or publishing always needs the owner's explicit OK.

## Model and effort

This is a default, not a proven best. See [research 01 §2–§4](research/01-ai-development.md#2-sonnet-55-vs-opus-55).

| Work | Model and effort |
|---|---|
| Features, debugging, design, anything vague, long sessions | Opus 5.5, **high** |
| Hard bugs, architecture, security reviews | Opus 5.5, **xhigh** (or max) |
| Mechanical edits, doc updates, renames | Sonnet 5.5 (or `/model opusplan` when limits are tight) |
| Opus at high effort still stuck | Fable 5.2, or Opus at max |

* Change the model with `/model` and the effort with `/effort`.
* Before switching routine work to Sonnet for good, run the 4-task A/B test in research 01 §2.

## Sessions

* **One goal per session.** Start a fresh session (`/clear`) for unrelated work.
* **Plan first:** use plan mode for anything hard.
* **Find the cause before changing code:**
  * **Bugs:** reproduce first, then fix the cause.
  * **Visual work:** screenshot first.
  * **Performance work:** take a baseline first.
* **Getting stuck:** after **2 failed attempts** at the same thing, stop. Write down what failed and why, then change approach or start fresh.
* **Saving progress:**
  * Commit at each working milestone, with the owner's OK.
  * At minimum, write progress notes into a file, so that a usage limit or a crash loses nothing.
* **Running sessions in parallel:** give each one its own **worktree**. Never let two sessions edit the same files.
* **Reviewing big changes:** review in a **fresh** session with `/code-review`. The writer is not an independent reviewer.

## Skills

Project skills live in `.claude/skills/`. Claude loads one when a task matches it, or you can type its name:

| Skill | Use it to |
|---|---|
| `/winorbit-feature` | Build a new feature end to end: admission test → plan → Microsoft docs check → tests first → screenshots → review → done report |
| `/winorbit-verify` | Check a change against the definition of done and write the done report |
| `/winorbit-measure` | Take a performance baseline or compare against one (bench, start-up, sockets) |
| `/winorbit-ui-check` | Screenshot the real app across themes, modes and edges, safely |
| `/winorbit-release-check` | Walk the release gates before asking the owner to publish |

**Area rules** in `.claude/rules/` load only when Claude works in those folders:

* `windows-apis.md`: check every Windows API in Microsoft's docs before using it.
* `island-and-ui.md`: all four edges, light and dark, tokens, accessibility, screenshots.

**Plugins installed (11 Dec 2026)**, all from the official Claude plugin directory and reviewed there:

| Plugin | What it adds |
|---|---|
| `microsoft-docs` | Microsoft's official Learn MCP server. Real API signatures and minimum Windows builds instead of guesses |
| `superpowers` | Skills for test-driven development, systematic debugging and verify-before-done (336k GitHub stars) |
| `pr-review-toolkit` | Review agents, including a silent-failure hunter (useful for the 89 empty `catch {}` blocks) and a test-coverage reviewer |
| `claude-md-management` | Audits and tidies CLAUDE.md and AGENTS.md |

**Third-party skills, plugins and MCP servers:**

* Install them only from Anthropic's official marketplace, or after reading every file they contain. They run with your permissions, and malicious ones exist.
* None are required for WinOrbit.

## Guard-rails

`.claude/settings.json` in this repo makes Claude **ask** before it:

* runs `git push`;
* runs `gh release`;
* merges a pull request;
* runs `git reset --hard` or `git clean`.

It **refuses** force-pushes outright.

On native Windows, Claude Code has no sandbox, so these rules and your approvals are the safety net. Keep them.

Claude must never:

* change Windows security settings;
* delete anything outside the repo or its scratch folder;
* sign in or create accounts;
* send personal data anywhere.

## Tools

Everything here is free. Installed on the development PC (10 Dec 2026): PresentMon console, Sysinternals Suite and Windows Performance Analyzer (Store), dotnet-trace, dotnet-gcdump, dotnet-counters, Stryker.NET. Added 11 Dec 2026: Accessibility Insights, VirtualBox and Visual Studio Community (.NET desktop workload). All three needed the owner to click Yes on the admin prompt. Installs that need an admin click or Store terms wait for the owner to be at the PC.

| Tool | Why | Install |
|---|---|---|
| PresentMon (Intel) | Frame timing for live glass, Music Mode and games | `winget install Intel.PresentMon.Console` |
| Sysinternals Suite | Process Explorer (private bytes, GPU), TCPView (proves zero network), Process Monitor | Microsoft Store app `9P7KNL5RWT25` (in Dec 2026 winget's `Microsoft.Sysinternals.Suite` failed its own hash check because Microsoft updates the zip in place; never bypass the check) |
| Windows Performance Analyzer | Wake-ups, CPU and GPU traces. WPR, the recorder, is built into Windows | Microsoft Store app `9N0W1B2BXGNZ` |
| Accessibility Insights for Windows | Automated accessibility checks | The signed MSI from `microsoft/accessibility-insights-windows` GitHub releases (not in winget) |
| VirtualBox | A Windows 10 test VM; Windows Home has no Hyper-V or Sandbox | `winget install Oracle.VirtualBox` |
| .NET diagnostic tools | CPU traces, heap snapshots, live counters | `dotnet tool install -g dotnet-trace`, then the same for `dotnet-gcdump` and `dotnet-counters` |
| Stryker.NET (optional) | Mutation testing: finds weak tests | `dotnet tool install -g dotnet-stryker` |
| Visual Studio 2026 Community | Live Visual Tree and XAML Hot Reload on the running app, memory/CPU profilers, debugger | `winget install Microsoft.VisualStudio.Community --override "--add Microsoft.VisualStudio.Workload.ManagedDesktop --includeRecommended --passive --norestart"` (needs an admin click) |

Hardware beats software here. Borrowing a laptop and a second monitor for one afternoon tests more than any tool above.
