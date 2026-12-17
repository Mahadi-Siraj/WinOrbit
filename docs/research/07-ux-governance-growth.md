# Parts XIV–XVII: accessibility and UX, licensing and governance, marketing and growth, managing development

Answers to topics 73–86. Labels and sources are explained in [README.md](README.md).

---

## 73. Accessibility

**Which standards apply (73.16) [B].**

* For native desktop software, the reference is **WCAG 2.2 applied through W3C's WCAG2ICT note** (2024, updated 2025) ([W3C](https://www.w3.org/TR/wcag2ict/)), plus Microsoft's Windows accessibility guidance (UI Automation).
* WCAG2ICT is informative, but many laws (EN 301 549 in the EU, Section 508 in the US) build on it.

**Screen readers, keyboard, focus (73.01–73.05) [Unknown — not yet audited].**

* WPF exposes controls to UI Automation automatically, but **custom-drawn controls** do not:
  * the island;
  * widgets;
  * tiles drawn as `Border`s with click handlers;
  * glyph buttons.
* They need `AutomationProperties.Name`, a role (a `Button` or a custom `AutomationPeer`) and keyboard focusability.
* Run **Accessibility Insights for Windows** (free, Microsoft) "FastPass" on the main window and the island.
* Expect missing names on icon buttons and non-focusable tiles.
* **Keyboard:** every action must be reachable without a mouse, and the focus outline must be visible on glass. Use 2 px in the accent colour plus an outer dark ring for contrast.

**Text size and contrast (73.06–73.07).**

* Honour Windows' "Text size" setting (Accessibility › Text size). WPF doesn't apply it automatically; read `UISettings.TextScaleFactor` and scale the type tokens.
* Themes: the engine enforces a minimum tint and a text-contrast fallback (6:1 for palette text). Add an automated contrast test per theme × mode (partly exists in `PaletteThemeTests`).

**Status, motion, flashing (73.08–73.12).**

* Status must not rely on colour alone (§22.12).
* Reduced Motion follows Windows' "Animation effects" setting (`SPI_GETCLIENTAREAANIMATION`). Island changes are required to work with it (AGENTS.md).
* **Flashing:** audio-reactive visuals must never flash more than **3 times per second** over a large area (WCAG 2.3.1). Brightness pulses must stay below that and change smoothly. Add a hard limiter in the visualiser.
* Music Mode should have a **low-stimulation preset**: Minimal Mono, no pulses.

**Themes and glass (73.13–73.14).** User themes go through the same contrast fallback. The global **"Reduce transparency"** option (Windows' "Transparency effects" off, or WinOrbit's own) should turn every glass surface solid. Check that every surface honours it.

**Is accessibility optional polish? (73.15) [Challenge].** Today, yes — it has never been audited. It should be a release gate for new UI: names, keyboard, contrast and Reduced Motion.

## 74. First run and settings complexity

**What a first launch should do (74.01–74.07).**

* A first-run welcome with starting styles exists (Wave 2). It should be at most 3 steps, fully skippable:
  1. Pick a look (3–4 presets shown live).
  2. Choose where the island sits.
  3. Optional extras with clear privacy labels — weather, lyrics, notifications, clipboard — **all off by default**.
* Then show the island doing something (a demo card) so the user sees the point in 5 seconds.

**Settings (74.08–74.15).**

* **Simple mode:** at most about 8 visible options per page; everything else behind "More options".
* **Grouping:** by what the user wants to do (Island, Look, Desktop, Controls, Privacy, About), not by implementation.
* **Settings search** exists.
* Every technical term gets a one-line plain explanation under it.
* Live preview for anything visual.
* Risky settings (anything that changes Windows) show a 10-second "Keep this change?" with automatic revert.
* "Restore defaults" per page.

**Discovery and the no-docs test (74.16, 74.18).**

* Help users discover features with occasional "Did you know" tips in the island's resting state. Make them optional and rare (≤ 1/day, first week only).
* **Test:** ask someone who's never seen WinOrbit to "make the island show your music and put a clock widget on your desktop" with no help. Time it. Note where they get stuck.

**Too many settings? (74.17) [Challenge].** Probably yes. The settings surface grew with every feature. An audit counting visible options per page is the first step.

## 75. Profiles, themes, desktop sets

**What profiles change (75.01–75.06).**

* Profiles = **behaviour plus look** bundles, triggered by conditions (app running, time, battery).
* Precedence when conditions conflict: an explicit user choice beats an automatic one; the most specific condition wins; ties go to the most recently activated.
* Always reversible: leaving a profile restores the previous state, including Windows settings (backed up).
* Changes the user makes while a profile is active should be asked about: "save to profile or keep just for now".

**Desktop sets (75.07–75.13).**

* **Validation on import:**
  * missing fonts fall back to Segoe UI Variable;
  * missing wallpapers keep the current one;
  * sizes and positions are clamped;
  * unknown widget kinds are skipped with a note;
  * a 1 MB file limit.
* Positions are stored as screen fractions, so sets adapt to other monitors.
* A "resources" line (number of widgets, live glass on or off) helps people choose light sets.
* **Export:** export everything as one `.zip` (settings minus personal data). The privacy check before export must strip:
  * note contents;
  * the calendar;
  * clipboard pins;
  * the weather city;
  * file paths (the shelf);
  * the AI key.

**A community gallery (75.12).** Later: GitHub Discussions with set files is enough. No server.

**Overlapping concepts (75.14–75.15) [Challenge].** Themes, profiles, surfaces, materials and desktop sets overlap and confuse people. Simplify to three ideas:

* **Look** (theme + material);
* **Layout** (desktop set);
* **Automation** (profiles switch looks and layouts).

---

## 76. Licensing (GPL-3.0)

**Is GPL-3.0 right, and what does it allow? (76.01–76.07) [B: GNU FAQ].**

* GPL-3.0 grants everyone the right to run, study, change and **redistribute — including selling — copies** ([GNU FAQ](https://www.gnu.org/licenses/gpl-faq.html), [Selling free software](https://www.gnu.org/philosophy/selling.html)).
* Anyone who **distributes** a copy or a modified version must pass on the same rights and provide the source.
* Private modifications that are never distributed **don't** have to be published.
* A commercial derivative is legal **if** it stays GPL-3.0 and ships its source. Nobody can make a closed-source version of WinOrbit's code.

**"Free and open forever" (76.04, 76.18) [Challenge].**

* The README's idea that "every copy and fork must remain free and open" is right about *open*, but not about *price*. People may legally charge for WinOrbit copies. If you want to stop others selling it, GPL won't do that. Only the **trademark** (the name and logo) can stop confusion with your version (§76.17).
* As the copyright holder, you can re-license your own code later. Contributions from others, though, stay GPL unless they sign a contributor agreement. That is fine for a free project.

**Attribution and third-party code (76.08–76.10).**

* Keep the `LICENSE`.
* Add a `THIRD-PARTY-NOTICES.md` for any copied snippets (MIT/BSD code needs its notice kept), shaders and fonts.
* Contributions come in under GPL-3.0 (inbound = outbound); state that in CONTRIBUTING.md.

**AI-generated code (76.11–76.12) [B/C: US Copyright Office, *Copyright and Artificial Intelligence, Part 2*, Jan 2025; jurisdiction-dependent].**

* Purely AI-generated material without enough human creative control may **not be copyrightable** in the US. Human selection, arrangement and edits can be.
* So the strength of the GPL over the AI-written parts is uncertain. Your design decisions, selection and direction help.
* AI can occasionally reproduce memorised code. The risk is low for app-specific code and higher for well-known algorithms. Don't ask an AI to "copy how app X does it" from leaked or closed source.

**Assets (76.13–76.14).**

* Icons: Segoe Fluent Icons is licensed for use on Windows in apps, so don't redistribute the font file. Your own `LineIcons` are yours.
* Fonts: OFL is fine.
* Shaders: your own, or MIT with notice.
* Demo wallpapers and music in promo videos need licences — use your own art, CC0, or YouTube Audio Library tracks.

**Competitor designs and the trademark (76.15–76.17) [C/Inference — not legal advice].**

* UI *ideas* (an island that morphs) aren't protected, but specific artwork, icons and trade dress can be. Don't copy a competitor's exact visuals.
* "Dynamic Island" is Apple's product feature name. Describe WinOrbit as "a Dynamic Island–style app for Windows" or "an island for Windows" rather than "Dynamic Island for Windows" in titles or store names. This avoids trademark trouble and Store rejections.
* Protect your own name by using it consistently and keeping the domain and handles. A registered trademark costs money; it is unnecessary until there's real traction.

## 77. Contributions and community

**Do you want contributors? (77.01–77.03).** Start with **testers before developers** (77.14).

* Experienced developers may hesitate to contribute to an AI-written codebase. Large partial classes and the global `Hub` raise the entry cost.
* Good docs (DEVELOPER-GUIDE, ARCHITECTURE, these answers) lower it.

**Reviewing other people's code (77.04–77.09).**

* Run `/code-review` and `/security-review` on every pull request, plus CI.
* **New dependencies** need your explicit OK (zero-package rule).
* Ask contributors to say if a change was AI-generated: transparency, not a ban.
* There is already a CONTRIBUTING.md and CODE_OF_CONDUCT.md.

**Running the community (77.10–77.13).**

* Label 3–5 small, well-described "good first issue"s.
* Credit contributors in release notes.
* Private vulnerability reports: GitHub "Report a vulnerability" (private advisories), linked from SECURITY.md.
* Close pull requests after 30 days of silence, politely.

**Can you maintain it? (77.15–77.16) [Challenge].** Responsibly maintaining a community project takes time to answer issues within a week. You can, with templates and saved replies.

* To reduce dependence on one maintainer and one AI provider:
  * keep the docs that explain *why*;
  * keep the code in plain, mainstream C#;
  * keep tests that any developer (or other AI) can run.

## 78. Sustainability of a free project

**Ongoing costs (78.01–78.02) [Measured].**

* Hosting: free (GitHub).
* CI: free on public repos.
* Store: free (individual).
* Signing: free (SignPath) or the Store.
* The real ongoing costs are **your AI subscription and your time**.

**If something outside you changes (78.03–78.04, 78.12).**

* **AI subscription gets dearer:** the docs, tests and plain code mean another tool (or a cheaper model) can continue the work.
* **A free online service becomes paid:** every online feature is optional and isolated in `Network.cs`, so if Open-Meteo or LRCLIB change, only that feature stops working; the core needs no internet.

**Donations and sponsors (78.05–78.09).**

* GitHub Sponsors or Ko-fi links are fine if you want them. Expectations come with money, so promise nothing beyond "thanks".
* Sponsorship from companies can pressure features or privacy; decline anything that touches privacy or adds ads.

**Handing over (78.10–78.11, 78.13–78.14).** If you lose interest, an archived, documented GPL repo lets someone fork and continue. Supporting every feature forever is unrealistic for one person — hence the feature-admission rules (§19).

**Sustainable model:** free, open, no servers, optional donations, a small and stable core.

---

## 79. Branding

**Is the name strong, and is it distinctive? (79.01–79.04).**

* "WinOrbit" is memorable, says Windows, and suggests things orbiting the island. It's good.
* Identity today comes from the liquid glass, the wallpaper-matched accent and the WidgetLook typography.
* The icon should be tested at 16, 24 and 32 px on light and dark taskbars; a premium icon is simple at small sizes.

**One system everywhere (79.05–79.08, 79.14).**

* One colour palette and one typeface (Segoe UI Variable, or a free display face for headings) across the app, README and videos.
* The signature animation is the **droplet split/merge** — use it in every promo.
* Music Mode shouldn't have separate branding: keep "WinOrbit Music" as a mode name only.

**What to lead with (79.09–79.13) [Challenge].**

* Lead with **"looks premium, costs nothing — free, private"**. Visual first (it's what spreads on Reels), with "private and free" as the trust line.
* "Featherweight" should be used carefully until the RAM claim is fixed (§42).
* **Tagline check:** "A Dynamic Island, a Control Centre, widgets, a launcher and liquid-glass theming — in one free, private, featherweight app" is accurate except "featherweight" (private bytes ~240 MB). It is also a list, not a promise.
* Try instead: **"Your desktop, alive. Free and private."**
* Develop your own identity rather than borrowing Apple's: Apple-inspired is fine as a hook, but the signature (liquid droplets, wallpaper-matched glass, Windows-native interactions like drop and scroll) is yours.

## 80. Demos and promo videos

**What works in short videos (80.01–80.06) [Measured: your earlier Short tests and the promo-video rules].**

* Calm, product-launch-style edits: calm cards, kinetic type, about 60 s, top 3–5 features. Heavy phonk edits were rejected.
* **Hook:** the first 1–2 s must show the transformation — a plain desktop becoming the WinOrbit desktop, or the island morphing.
* The "Triple Hook" (visual + text + audio hook in the first 3 s) applies well to software demos.
* Show transformation first, then 2–3 practical moments (music, timer, drag to shelf).
* Music Mode is perfect for Reels: lyrics over art, with real song audio you're allowed to use.

**Recording honestly (80.07–80.12).**

* Record at **60 fps, 1080p or 1440p** with Windows Graphics Capture (OBS) or WinOrbit's own recorder. Never speed up footage without saying so.
* Use real functionality. Demo-only data (fake notifications from `Demo()`) is fine for showing a feature, but put a small "demo" label in the corner or say it in the caption.
* Performance claims in videos must match the README's measured numbers, with the date.

**Music, imagery, AI help (80.13–80.14).**

* **Music:** licence-free tracks (YouTube Audio Library) or Instagram's in-app library for Reels. Don't put copyrighted lyrics on screen in promos.
* AI can storyboard, write captions and generate b-roll, but must not generate fake UI that the app can't do.

**Making it look better than it is (80.15–80.16) [Challenge].** Promo videos with perfect wallpapers and staged moments can overpromise. An honest mix is "looks like this" plus a 5-second real, un-staged clip.

## 81. GitHub presentation

**What the README should do (81.01–81.08) [Inference + Measured].**

* The README is long (a 240-line feature tour). For ordinary users, put:
  1. one hero image or GIF;
  2. the one-line promise;
  3. a **big Install button** (Store link once live, then winget, then the installer);
  4. 6 screenshots;
  5. "Is it safe?" (privacy, open source, signed status);
  6. a link to the full feature list in the user guide.
* Move the technical detail (build, architecture, tests) to `docs/`.
* Release notes should lead with user-visible changes.
* Every technical claim links to its evidence (the benchmark JSON, the test report). Keep known limitations visible — honesty builds trust.
* **Factual fixes needed now:**
  * "267 unit tests" → current count;
  * the RAM figure (quote private bytes too);
  * "no automatic update checks" → "off unless you turn them on".

**Website and guides (81.09–81.10).** A website isn't needed yet; GitHub Pages from `docs/` is free if wanted. Keep a beginner user guide and a separate developer guide (exists).

**Saying it was AI-written (81.11–81.12) [Challenge].**

* The README says the code was written by AI with Claude Code. Being honest is right. Some developers will distrust it; most users won't care.
* What helps credibility is **evidence of rigour**: tests, CI, a privacy ledger, signed builds, honest numbers. Keep the disclosure short and factual, next to the evidence.

**Consistency and developer trust (81.13–81.14).**

* Are the README, release notes and app consistent? **No** — three mismatches found (§81.01).
* Developers trust reproducible benchmarks, a clean build from a fresh clone with one command, CI badges, and a short architecture doc that admits trade-offs.

## 82. Growth, feedback, retention

**Reaching people for free (82.01–82.06) [Measured: your earlier Reddit attempts].**

* Reels and Shorts work.
* Reddit works only within each subreddit's rules. From earlier attempts:
  * r/dotnet removed posts on weekends without flair, and doesn't allow AI-written posts;
  * r/opensource needs a 1-year-old account;
  * r/csharp Rule 7 applies.
* Good fits: r/Windows11, r/Windows10, r/desktops, r/Rainmeter (carefully, on topic).
* Rules of thumb:
  * Follow each sub's self-promotion rules.
  * Post as "I made this, here's what it does and the trade-offs", and reply to every comment.
  * Spam = the same post in many subs within a day.
  * Independent reviews: reach out to small Windows-customisation YouTubers with a short, honest pitch and a signed build. This needs your OK per message.

**Measuring without telemetry (82.07–82.09).**

* GitHub release download counts include bots and re-downloads, so treat them as rough.
* The Store dashboard gives install and crash counts (Microsoft-collected, not WinOrbit telemetry).
* Retention without telemetry: an opt-in survey after 2 weeks ("still using it?") linked from About. Never automatic pings.

**Handling feedback (82.10–82.13).**

* **Prioritising suggestions:** repeated × fits the identity × cheap. Use GitHub issue reactions as votes.
* **"Missing feature" complaints:** thank them, link the roadmap, explain any "no" with the principle.
* **Performance complaints:** ask for the About & Diagnostics summary plus `--memory-report`.
* **Support load:** an FAQ for SmartScreen, the Store, "why so much RAM", "Windows 10?".

**Vanity metrics and real success (82.14–82.16).** Stars, downloads and views are vanity metrics in isolation. Real success:

* people still using it after a month (surveys);
* unprompted recommendations;
* a low crash/issue rate per install;
* Store rating ≥ 4.5.

Product-market fit signs: people complain when something breaks (they depend on it), and strangers make videos about it.

---

## 83. Roadmap and priorities

**Recommended order (83.01–83.08, 83.17) [Inference — your decision].**

1. **Save and stabilise what's built.**
   * Commit the December work in small commits.
   * Run the code review.
   * Fix the README facts.
   * Ship **2.1 as a beta**.
2. **Trust.**
   * Store listing (free signing).
   * The SignPath application.
   * Release-approval gate.
   * GitHub secret scanning.
3. **Reach.**
   * Laptop, multi-monitor and DPI, Windows 10 VM.
   * Beta testers.
   * Fix what breaks.
4. **Quality foundations.**
   * Performance budgets plus a regression check.
   * Accessibility pass.
   * Safe mode.
   * Silent-catch cleanup.
5. **Then new features**, through the admission test (§19). Music Mode presets come first, since the music view exists.

* Compatibility comes **before** Music Mode (83.02). Architecture fixes go in **only where they unblock** something (83.03). Signing comes **before** features (83.04).
* **Highest-risk areas (83.06):**
  * the uncommitted work;
  * undocumented APIs;
  * untested hardware;
  * live glass on other GPUs;
  * the notification listener without package identity.

**How to rank work (83.09–83.12).**

* **Features:** the evidence bar (§13.16), then value × reach ÷ cost.
* **Bugs:** crash/data loss > broken core feature > wrong info > cosmetic.
* **Tech debt:** rank by "blocks a planned feature" or "causes bugs", never by tidiness.
* **Architecture experiments:** in branches, time-boxed (2 sessions).

**Milestones and unfinished work (83.13–83.15).**

* Use milestones: 2.1 beta → 2.1 → 2.2.
* Each major feature has written completion criteria before work starts (see the playbook template).
* Partly done features: behind an off-by-default experimental switch, or in a branch, never half-shipped.

**Is the roadmap evidence-based? (83.16) [Challenge].** It has mostly followed the latest inspiration: reels → features. The 21-app test was the evidence-based exception. Use it as the model.

## 84. Running a Claude Code session

**Shape of a good session (84.01–84.09).**

1. **Start:**
   * read AGENTS.md (auto) and the playbook;
   * check `git status`;
   * state the goal and acceptance criteria.
2. **Difficult tasks:** start in **plan mode** (Shift+Tab or the mode picker) and approve the plan.
3. **Visual tasks:** start with screenshots of the current state.
4. **Performance tasks:** start with a measured baseline.
5. **Bug fixes:** start by reproducing the bug, then fix the cause.
6. **Scope:** one problem per session, or a few closely related ones. Unrelated work gets a new session.
7. **Interruptions:** commit (or at least write `docs/research/SESSION-NOTES.md`) at each milestone, so a usage limit or crash loses nothing. The inspiration-research session stopping at the weekly limit mid-task shows why.

**Going in circles (84.10–84.12).**

* Signs:
  * the same error three times;
  * fixes undoing previous fixes;
  * growing special cases;
  * "let me try another approach" repeatedly.
* What to do: stop, `/clear`, restart with a written summary of what failed. Or change approach, or ask a different model (`/model`) to review.
* After 2 failed attempts at the same thing, write down the hypothesis and test it before changing code again.

**Reporting decisions (84.13–84.14).**

* Claude lists the decisions it made without instruction ("I chose X over Y because Z") in the final message.
* It offers alternatives in plain words: what you'd **see** differently, not code terms.

**Rewarding code over solutions (84.15) [Challenge].** Big diffs feel productive. A 5-line fix with a test is often the better session.

**A verifiable result every session (84.16).** Every session ends with a commit or a written note, and evidence (§63).

## 85. Subscription and efficiency

**Plans and limits (85.01, 85.04–85.06, 85.10) [B: Claude Code docs; plan allowances UNVERIFIED].**

* Claude Pro works for WinOrbit, but Opus-heavy, long sessions hit limits quickly. The inspiration-research session hit the **weekly** limit.
* The docs confirm that subagents count against the same limits, with their own context windows ([costs](https://code.claude.com/docs/en/costs.md)).
* Exact Opus allowances per plan aren't stated in the docs; see [claude.com/pricing](https://claude.com/pricing).
* Max/Ultra give more usage, not a smarter model. Worth it only if limits block real work every week.

**Extra purchases (85.02).** You need **no paid apps**. Every tool recommended in the playbook is free.

**Spending less per result (85.03, 85.07–85.09).**

* There is **no automatic difficulty routing** in Claude Code (§4).
* Practical savings:
  * `/clear` between unrelated tasks;
  * keep CLAUDE.md/AGENTS.md short;
  * use subagents for big searches;
  * use Sonnet or a lower effort for routine edits;
  * use scripts (`tools/*.ps1`) for repeated measurements, so Claude runs one command instead of reasoning through steps.
* Good docs reduce re-reading: the developer guide plus these answers mean less exploration per session.

**Other providers and priorities (85.11–85.14) [Challenge].**

* A second provider is useful mostly for **independent review**, not for writing code.
* Optimising AI usage at the expense of quality is a bad trade. Spending more time tuning the workflow than shipping is a warning sign — this question list is partly that.
* **Cost of one verified feature:** roughly one or two long sessions for the build, plus one for the review and real-machine test. Track it informally.

## 86. Productivity and personal habits

**Honest observations, not judgements (86.01–86.10) [Challenge, from this project's history].**

* **Content vs building (86.01):** collecting hundreds of inspiration clips and a 1,500-question list is research; building and testing is development. Both are needed, but the balance has tipped towards collecting lately.
* **New tools vs mastering (86.02–86.05):** the Sonnet vs Opus debate, skill collections and agent teams are interesting, but the measured bottleneck is **verification on real hardware**. No model or tool solves that.
* **Direction changes and finishing (86.06–86.08):** the 2.0 → 2.1 sprint added 9 features in one week, and the multi-monitor and laptop test is still open. Finish-before-start would help: one feature "done" (tested on 2+ machines) before the next.
* **Visible vs invisible work (86.09):** visible features are more fun than signing, tests and accessibility. Schedule invisible work deliberately (§83).
* **Avoiding learning (86.10):** AI makes it possible to skip learning. Learning a little (§11) makes you a better director.

**Measuring yourself (86.11–86.18).**

* Your contribution: decisions, taste, testing on real use, and saying no.
* Measure progress by **verified outcomes**: features that passed the definition of done, closed bugs, users retained. Not by lines of code or features started.
* Rough balance for a release cycle: 15 % research, 15 % planning, 40 % building, 30 % testing and polish.
* **Consistent direction:** re-read §15 (identity) before approving any feature.
* **Technical decisions without being an expert:** ask Claude for options in terms of what you'd *see*, *risk* and *give up*, plus its recommendation.
* **Balancing with everything else:** time-box WinOrbit (e.g. fixed evenings and weekends). Releases can wait; other deadlines can't. The project is better with a steady pace than with bursts.
* **What needs *you*:**
  * taste;
  * priorities;
  * testing on real use;
  * approving pushes and releases;
  * talking to users;
  * anything with your accounts.
* **Is the process improving?** Fewer bugs reported per release, fewer "it doesn't work on my PC" issues, and shorter time from idea to verified done.
