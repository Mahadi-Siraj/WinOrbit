# WinOrbit research answers (10 December 2026)

These files answer the **WinOrbit Master Research Question List** (100 topics, about 1,500 questions; source: `docs/QS that needs ANS.docx`).

* **Where they come from:** the repository itself, measurements on the development PC, the official docs for Claude, Microsoft and W3C, and the web research listed at the bottom.
* **How they are written:** answers are grouped by topic and cite the question numbers they cover. Every **[D]** (direct) question gets an explicit answer.
* **How to use them:** read [../PLAYBOOK.md](../PLAYBOOK.md) first. It turns these answers into the rules that every future session follows. Come back here for the reasoning and evidence.

| File | Covers | Topics |
|---|---|---|
| [01-ai-development.md](01-ai-development.md) | Part I: AI, vibe coding, models, effort, routing, Claude Code, tools, agents, skills, context, prompting, learning | 1–11 |
| [02-research-and-product.md](02-research-and-product.md) | Parts II–III: reel research, evidence, product identity, competition, users, feature discipline | 12–19 |
| [03-design-and-music.md](03-design-and-music.md) | Parts IV–V: premium design, design system, colour, type, motion, island interaction, Music Mode | 20–33 |
| [04-engineering.md](04-engineering.md) | Parts VI–VIII: stack, modularity, dependencies, events, threading, liquid glass, GPU, performance | 34–47 |
| [05-features-and-compatibility.md](05-features-and-compatibility.md) | Parts IX–X: media, Control Centre, activities, widgets, launcher, calendar, new ideas, plugins, Windows, monitors, laptops, failures | 48–59 |
| [06-quality-security-release.md](06-quality-security-release.md) | Parts XI–XIII: tests, UI automation, hardware/beta, verifying AI work, release gates, privacy, security, signing, installers, updates, git/CI | 60–72 |
| [07-ux-governance-growth.md](07-ux-governance-growth.md) | Parts XIV–XVII: accessibility, onboarding, profiles, licensing, community, sustainability, brand, videos, README, growth, roadmap, sessions, usage, habits | 73–86 |
| [08-challenges-and-standards.md](08-challenges-and-standards.md) | Parts XVIII–XXI: challenging earlier answers, codebase audit, governing questions, ambition, the ultimate standard | 87–100 |

## Feature, UI/UX & Design Research Inventory (15 December 2026)

A second, feature-focused question list (76 topics, about 1,500 questions; source: `docs/Features qs.docx`, kept private). Its topic numbers are separate from the list above. The answers are **research, not decisions**: nothing here is built yet. Candidates that pass go into [FEATURES.md › Research candidates](../FEATURES.md#research-candidates-15-dec-2026), and decisions into [DECISIONS.md](../DECISIONS.md).

| File | Covers | Topics |
|---|---|---|
| [09-product-and-competitors.md](09-product-and-competitors.md) | Part I: identity, gaps, audiences, the three new competitors (tested 15 Dec), the competitor feature verdicts | 1–5 |
| [10-island-motion-and-glass.md](10-island-motion-and-glass.md) | Parts II–III and VI: the island's states, shapes, context, motion, morphing, micro-interactions, activity motion; liquid glass, materials, glow, wallpaper-aware design | 6–13, 26–29 |
| [11-music-mode.md](11-music-mode.md) | Part V: Music Mode, layout, constellation/flowing/liquid lyrics, sync, visualisers, backgrounds, presets, artwork, cinematic use | 14–25 |
| [12-design-activities-controls-widgets.md](12-design-activities-controls-widgets.md) | Parts VII–XI: design system, typography, icons, themes, Settings, onboarding, live activities, notifications, Control Centre, flyouts, widgets, clocks, desktop sets, wallpapers, the music player, radio | 30–49 |
| [13-modes-ai-devices-edge-cases.md](13-modes-ai-devices-edge-cases.md) | Parts XII–XVI: launcher, clipboard and shelf, Focus/Gaming/Study/Night modes, smart context, coding agents, AI, plugins, weather, prayer times, devices, fullscreen, input, accessibility, performance | 50–67 |
| [14-feature-decisions-and-inventory.md](14-feature-decisions-and-inventory.md) | Parts XVII–XX: keep/refine/merge verdicts for every existing feature, candidate inventories, the reel and music references, the scoring framework, challenging the owner's decisions, the final experience | 68–76 |

**The 10 findings that matter most from this round:**

1. **The next headline is still Taskbar-free mode** (dock + island status), and the inventory doesn't mention it at all. It's the gap no island competitor fills. ([09](09-product-and-competitors.md), [14 §76](14-feature-decisions-and-inventory.md#76-the-final-winorbit-experience))
2. **Music Mode = a room you enter from the island**: the art morphs out, calm line lyrics by default, Constellation (glass droplets + liquid bridges) as the showcase, liquid colour as a *background*, not a fight with the words. Ship two presets first. ([11](11-music-mode.md))
3. **Curate, don't add:** 17 clocks → 8–10 visible, 13 themes → 6–8 in families, 6 profiles → 4. Demote the Rainmeter manager, tweaks and Eyes. Remove nothing. ([14 §68](14-feature-decisions-and-inventory.md#68-existing-features-keep-redesign-merge-or-remove))
4. **Onboarding and Settings Home are the first things to redesign:** they shape first impressions more than the island does. ([12 §34–35](12-design-activities-controls-widgets.md#34-settings))
5. **Island (exuupery) is now the strongest competitor on features:** ferrofluid pill, command bar, click-through mode, focus-safe paste, agent approvals. Its approvals-from-the-pill idea is risky; WinOrbit should stay status-only by default. ([09](09-product-and-competitors.md), [13 §58](13-modes-ai-devices-edge-cases.md#58-coding-agents))
6. **rajsriv measured at 104 MB private and 1.5 % idle CPU** (WinOrbit: 61 MB, 0.08 %), and it writes a Run key and goes online without asking. Lightness and consent remain real advantages. ([09](09-product-and-competitors.md))
7. **Weather needs an attribution line:** Open-Meteo's data is CC BY 4.0. ([13 §61](13-modes-ai-devices-edge-cases.md#61-weather))
8. **Prayer times fit as an offline module** (an MIT-licensed calculation ported into the app, no network). ([13 §62](13-modes-ai-devices-edge-cases.md#62-prayer-times-and-world-clock))
9. **Device battery must be honest:** Bluetooth LE has a documented battery service; classic Bluetooth has no public API. ([13 §63](13-modes-ai-devices-edge-cases.md#63-devices))
10. **A scoring card (16 dimensions, 0–3) decides what gets built**, with automatic rejection for injection, admin or default network access. ([14 §74](14-feature-decisions-and-inventory.md#74-feature-comparison-framework))

## Evidence labels

| Label | Meaning |
|---|---|
| **[Measured]** | Measured or counted in this repo or on the development PC (date given) |
| **[B]** | Official documentation (Microsoft, Anthropic, W3C, GNU) |
| **[C]** | Credible third party (studies, maintainers, established press) |
| **[D]** | Single demo, marketing claim or anecdote |
| **[Inference]** | Reasoned recommendation, not measured. Test it before treating it as fact |
| **[Challenge]** | Questions an assumption or an earlier answer |
| **UNVERIFIED** | Could not be confirmed; check before relying on it |

## The 15 findings that matter most

1. **The bottleneck is verification, not intelligence.** No model choice fixes the fact that WinOrbit has only been tested on one desktop: NVIDIA, one 1080p 60 Hz monitor, an Insider build of Windows 11. Laptops, multi-monitor/high DPI, AMD/Intel GPUs and Windows 10 are untested. ([06 §62](06-quality-security-release.md#62-hardware-testing-and-beta-testing))
2. **About two weeks of work is uncommitted.** 51 files and about 2,400 lines on `liquid-glass`. That is the single biggest immediate risk. Commit it in feature-sized pieces. ([04](04-engineering.md), [06 §72](06-quality-security-release.md#72-git-github-actions-source-control))
3. **Three public claims are out of date:**
   * the README says "267 unit tests" (there are 833 cases);
   * "about 80 MB RAM" is a trimmed working-set figure (private bytes are 170–276 MB);
   * "no automatic update checks" (2.0 added an opt-in one).

   Fix the wording before the next release. ([04 §42](04-engineering.md#42-checking-winorbits-performance-claims), [06 §65](06-quality-security-release.md#65-winorbits-privacy-claims))
4. **The fastest trust gain is free:** the Microsoft Store (free for individuals since Sept 2025, signed by Microsoft, no SmartScreen warning), plus the SignPath Foundation application for direct downloads. Azure Artifact Signing is not available to individuals outside the US and Canada. EV certificates no longer skip SmartScreen. ([06 §69](06-quality-security-release.md#69-code-signing-smartscreen-reputation))
5. **No published evidence makes Opus 5.5 better than Sonnet 5.5 for this project.** Anthropic publishes no head-to-head numbers. The earlier "95.6 % vs 86.5 %" scores were made up. The sensible default is Opus 5.5 at high effort for open-ended work and Sonnet for mechanical work, confirmed with a 4-task A/B test on this repo. ([01 §2](01-ai-development.md#2-sonnet-55-vs-opus-55))
6. **Claude Code has no automatic difficulty-based model routing.** It has `opusplan` (Opus plans, Sonnet executes), subagents pinned to a model, and fallback models. ([01 §4](01-ai-development.md#4-automatic-model-selection))
7. **On native Windows, Claude Code runs commands unsandboxed.** Guard-rails come from permission rules and hooks; this commit adds them. Third-party skills and plugins are a documented attack route, so install only from the official marketplace or after reading every file. ([06 §67](06-quality-security-release.md#67-security-of-ai-assisted-development))
8. **Speed is not quality.** METR measured experienced developers 19 % *slower* with AI, while they believed they were 20 % faster. GitClear measured rising duplication. The defence is process: small commits, tests that challenge, fresh-context review and measured claims. ([01 §1](01-ai-development.md#1-the-basic-strategy))
9. **Identity:** a Dynamic Island–style app that makes the desktop look designed, without costing performance or privacy. Feature admission needs evidence, "zero cost when off", a switch and tests. Radio and a wallpaper engine are rejected. Prayer times fit. ([02 §15](02-research-and-product.md#15-what-winorbit-is), [02 §19](02-research-and-product.md#19-feature-bloat-and-discipline), [05 §54](05-features-and-compatibility.md#54-new-feature-ideas-from-the-research))
10. **"Featherweight" is currently stronger than the evidence.** Nova Island runs at about 13 MB against WinOrbit's ~240 MB private bytes. Adopt published budgets and measure active states, not just idle. ([04 §43](04-engineering.md#43-performance-budgets))
11. **Music Mode should extend the island and the existing `MusicView`,** cost nothing while closed, and be honest about lyrics: LRCLIB gives line timing; word timing is rare and must be labelled "estimated". Lyrics are copyrighted, so fetch on demand and never redistribute. ([03 §26–33](03-design-and-music.md#26-music-mode-the-concept))
12. **Audio for a single app** (process loopback) is documented from build 20348, so treat it as Windows 11-only until tested. ([03 §30](03-design-and-music.md#30-audio-reactive-graphics))
13. **Accessibility has never been audited.** Custom-drawn controls need automation names and keyboard access, and visualisers must never flash more than 3 times a second. Use Accessibility Insights. ([07 §73](07-ux-governance-growth.md#73-accessibility))
14. **The release trigger is too loose:** any push that changes VERSION on `main` publishes. Move to tag-only releases with a GitHub environment approval, and pin third-party Actions by SHA. ([06 §72](06-quality-security-release.md#72-git-github-actions-source-control))
15. **Code health is reasonable for its size but shows AI habits:** 89 empty `catch {}` blocks, 26 `async void`, a forced GC plus working-set trim, a global `Hub` and a 1,376-line island class. Fix them incrementally, never with a big rewrite. ([08 §91–94](08-challenges-and-standards.md#91-code-quality-audit-first-pass))

## Main sources

* **Anthropic:**
  * [Models overview](https://platform.claude.com/docs/en/models/overview.md)
  * [Effort](https://platform.claude.com/docs/en/build-with-claude/effort.md)
  * Claude Code docs: [model config](https://code.claude.com/docs/en/model-config.md), [skills](https://code.claude.com/docs/en/skills.md), [memory](https://code.claude.com/docs/en/memory.md), [hooks](https://code.claude.com/docs/en/hooks.md), [permissions](https://code.claude.com/docs/en/permissions.md), [context window](https://code.claude.com/docs/en/context-window.md), [worktrees](https://code.claude.com/docs/en/worktrees.md), [plugin security](https://code.claude.com/docs/en/plugins/security.md), [sandboxing](https://code.claude.com/docs/en/sandboxing.md), [costs](https://code.claude.com/docs/en/costs.md), [desktop](https://code.claude.com/docs/en/desktop.md)
  * [Opus 5.5 announcement](https://www.anthropic.com/claude-opus-5-5)
* **Microsoft:**
  * [Code signing options](https://learn.microsoft.com/windows/apps/package-and-deploy/code-signing-options)
  * [SmartScreen reputation](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation)
  * [Free Store registration for individuals](https://blogs.windows.com/windowsdeveloper/2025/09/10/free-developer-registration-for-individual-developers-on-microsoft-store/)
  * [What's new in WPF (.NET 10)](https://learn.microsoft.com/dotnet/desktop/wpf/whats-new/net100)
  * [Process loopback](https://learn.microsoft.com/windows/win32/api/audioclientactivationparams/ne-audioclientactivationparams-process_loopback_mode)
  * [Grant identity to unpackaged apps](https://learn.microsoft.com/windows/apps/desktop/modernize/grant-identity-to-nonpackaged-apps)
  * [Timing and easing](https://learn.microsoft.com/windows/apps/design/motion/timing-and-easing)
* **Signing:** [SignPath Foundation](https://signpath.org/)
* **Testing tools:**
  * [PresentMon](https://github.com/GameTechDev/PresentMon)
  * [FlaUI](https://github.com/FlaUI/FlaUI)
  * [Appium Windows driver note on WinAppDriver](https://raw.githubusercontent.com/appium/appium-windows-driver/master/README.md)
  * [Stryker.NET](https://www.nuget.org/packages/dotnet-stryker)
* **Standards and licensing:**
  * [W3C WCAG2ICT](https://www.w3.org/TR/wcag2ict/)
  * [GNU GPL FAQ](https://www.gnu.org/licenses/gpl-faq.html)
* **Studies:**
  * [METR 2025 developer study](https://metr.org/blog/2025-07-10-early-2025-ai-experienced-os-dev-study/)
  * [GitClear AI code quality](https://www.gitclear.com/ai_assistant_code_quality_2025_research)
  * Agent-skill security studies: [arXiv 2602.06547](https://arxiv.org/pdf/2602.06547v2), [arXiv 2605.28588](https://arxiv.org/html/2605.28588)
* **Windows 10 support:**
  * [Windows 10 ESU to Oct 2027](https://tomshardware.com/software/windows/microsoft-extends-free-windows-10-security-updates-for-a-second-year)
* **Design and lyrics:**
  * [Apple WWDC23: Animate with springs](https://developer.apple.com/videos/play/wwdc2023/10158/)
  * [LRCLIB](https://lrclib.net/docs)

**Not verified here:**

* Exact Opus allowances per Claude plan.
* LRCLIB's data licence.
* Whether `UserNotificationListener` works in the unpackaged build.
* Every competitor's own performance claims.
