# Parts II–III: research, evidence, product vision, competition

Answers to topics 12–19 of the master question list. Labels and sources are explained in [README.md](README.md).

---

## 12. Researching the Instagram reels and posts

**State on 10 Dec 2026 [Measured].** A separate local ReelReader tool (kept outside this repo) downloaded and processed about 252 reels and posts from your DMs. About 10 image posts were left. Only a handful of `analysis.md` files and no `SUMMARY.md` were written before the session hit the weekly usage limit. So:

* **12.05:** you do **not** yet have access to all 350. ~252 were reached. The rest are missing, deleted, private, or were never shared into the DMs that were read.
* **12.06:** the earlier compiled summary (made in ChatGPT from your descriptions) is **not** built from the downloaded files. Treat it as a secondary summary.

**How to analyse each reel (12.01–12.04, 12.07, 12.17).** Do not analyse every frame (**12.19**). Look at state changes.

1. Scene-change detection (`ffmpeg -vf "select='gt(scene,0.3)'"`) picks the frames where something changes. Then add one frame every 0.5 s during motion, so animation timing can be estimated.
2. Whisper (local) transcribes speech. OCR reads on-screen text. Windows' own OCR already exists in WinOrbit (`Capture/ScreenText.cs`).
3. Record, per reel:
   * URL and who sent it;
   * the creator;
   * caption, pinned comment and top comments;
   * the app shown and whether it is a real app or a concept or video edit;
   * the features shown, with timestamps;
   * the motion seen (start→end frames, so duration ≈ frames ÷ fps);
   * colours (dominant palette from the key frames);
   * your reaction if you gave one.
4. Keep **observations** ("the island grows in about 9 frames at 30 fps ≈ 300 ms") apart from **interpretations** ("it feels premium because…") (**12.22**).

**Duplicates and dead links (12.08–12.09).**

* Find near-duplicates with a perceptual hash of the key frames plus the caption, and keep one record with "also sent: …".
* Record deleted or private reels as a row with status `unavailable`; never guess their content.

**Real app or video edit? (12.13–12.14).** Signs of an edit:

* motion blur that UI never has;
* camera moves or zooms on a "screen";
* transitions that cross the window edge;
* audio-synced cuts;
* no cursor, or a cursor that teleports.

An app is real if the creator links a download or a repo, or another person's video shows it. Without that, label it a **concept**. Concepts are inspiration, not evidence that something is buildable.

**Comments (12.15–12.16).**

* Useful comments name a problem ("does it work on 2 monitors", "RAM?", "where download").
* Generic praise ("fire", "W") and comment-farming ("comment X for the link") are not evidence. Count them only as attention.

**Is maximum collection necessary? (12.20–12.21) [Challenge, Inference].** No. The 21-app hands-on test (3 Dec 2026) told you more than the reels did. Real apps installed and measured beat videos. You are collecting faster than you convert: about 250 reels in, and the only decisions so far came from the competitor test.

**Rule:** a reel becomes a task only if it passes the evidence bar in §13.16.

**Rights (12.23).**

* Keep downloads private and local; do not republish clips.
* Quoting short observations in your own notes is fine.
* Your ReelReader rules (read-only, you sign in yourself, move slowly) are the right ones. Automated downloading may still break Instagram's terms, so keep it small and personal.

**A reusable research database (12.24).** One CSV or JSON row per reel, with the fields from step 3, plus:

* `verdict`: adopt / adapt / investigate / defer / reject;
* `why`;
* `winorbit_status`: exists / partial / missing.

ReelReader's per-reel folders plus a single `SUMMARY.md` and `index.csv` are enough.

## 13. Judging research quality

**What counts as credible (13.01–13.04).** In order of trust:

1. Something you measured yourself on a real install.
2. Official platform guidelines: Apple HIG, Microsoft Fluent / Windows design and Learn docs, W3C/WCAG.
3. Peer-reviewed or controlled studies.
4. Professional case studies with numbers.
5. Social-media demos.

When guidelines conflict (**13.05**), the platform you ship on wins: on Windows, follow Windows conventions unless you have a measured reason not to (see §17.10).

**Popularity is not quality (13.12–13.15) [Challenge].**

* Views measure attention, not usability.
* GitHub stars measure marketing reach, not reliability.
* Impressive demos often hide RAM use, focus stealing and broken edge cases. The 21-app test found most rivals call the internet by default, and one ships an affiliate button.
* Liking a design is one data point (n = 1), not demand.

**How confident is a claim? (13.09).** Grade every claim:

| Grade | Meaning |
|---|---|
| **A** | Measured here, reproducible with a script in `tools/` |
| **B** | Official documentation |
| **C** | A credible third party |
| **D** | A single demo or anecdote |
| **E** | AI inference with no source |

**Unverified competitor claims (13.06).** Record them as "claimed by X on date Y" until you measure them.

**Is a GitHub repo real? (13.08).**

* Build it from source.
* Check that its releases match its tags.
* Check open issues for "doesn't work".
* Check commit recency.
* Run it in a VM.

**Is a feature feasible? (13.11).** Three questions:

1. Is there a **documented** Windows API?
2. Can it run without injection or admin rights?
3. Can it be tested on the hardware you own?

If any answer is "no", it's an experiment, not a feature.

**The evidence bar before something becomes a task (13.16, 14.13).** At least one of:

* a repeated user request (two or more independent people);
* a gap found in a hands-on competitor test;
* a measured problem in WinOrbit itself.

**Plus** a feasibility check (13.11) and a one-line success measure.

## 14. Turning research into improvements

**Verdicts (14.01–14.06).** Each finding gets one:

| Verdict | Meaning |
|---|---|
| **Adopt** | Build as seen |
| **Adapt** | The idea fits, but give it WinOrbit's own form |
| **Investigate** | Needs a feasibility spike |
| **Defer** | Good, but not now |
| **Reject** | Breaks a principle (injection, telemetry, bloat) |

Before adding anything, check that WinOrbit doesn't already have it (**14.04**). The first competitor pass missed that the island already had 10 tabs.

**Scoring (14.03).** Score value (1–5) × reach (1–5) ÷ (complexity + risk + maintenance, each 1–5). That is a sorting aid, not a truth.

**Combining references (14.05).** Several references can become one design principle. For example, "the island never covers what you're doing for more than 2 s unless you asked" is a principle, not a feature.

**Research notes in skills, and keeping them fresh (14.07–14.09).**

* Put only **principles** in skills; keep raw research in `docs/research`.
* Date every research file. Old research is advice, not law. A newer measured result always overrides it.

**When an attractive concept fails a usability test (14.10).** Fix it or remove it; never keep it because it looks good in a video.

**Feature priorities (14.11–14.12) [Challenge].**

* The old S/A/B/C/D ranking was made from videos, not evidence, so treat it as opinion.
* Animated lyrics should **not** share priority with compatibility and reliability. Something broken on a laptop or second monitor loses users. Missing lyric effects don't.

**When to stop researching (14.14).** Once three sources agree, or after one week on a topic, build the smallest prototype and test it instead.

---

## 15. What WinOrbit is

**Recommended identity (15.01–15.06) [Inference, your decision].** WinOrbit is **a Dynamic Island for Windows that makes the desktop look designed, without costing performance or privacy.**

* The island is the core. Widgets and themes are the "looks" layer. Launcher, shelf and capture are conveniences.
* The single problem it solves best (15.04): *"I want my desktop to look like a designed product and show me live things, without installing six apps or giving up privacy."*
* First impression (15.05): the island morphing for music and a notification, within 10 seconds of the first run.

**Four identities weaken focus (15.03, 15.12) [Challenge].** Today WinOrbit is all four of: an island, a customisation suite, productivity tools and entertainment.

* Each extra one adds settings, test surface and RAM.
* Rivals beat it on single axes: Nova Island at ~13 MB, FluentFlyout on flyouts.
* Test: if a feature would be better as its own app (for example a wallpaper engine — WinOrbit integrates with Lively/Wallpaper Engine instead, which is right), it doesn't belong.

**Essential vs peripheral (15.07–15.08, 15.14).**

* **Essential:** island + live activities, media, Control Centre, themes/glass, a few widgets.
* **Peripheral:** AI chat, game bar, launcher calculator extras, Rainmeter manager, radio (not built — keep it that way).
* A stripped WinOrbit would be the island, Control Centre, media and themes. That is the version to make flawless first.

**Music Mode (15.10, 26.16).** Make it a mode of the island (an expanded panel and a full-screen scene), loaded only when opened, not a second brand. See Part V.

**What never changes, and what WinOrbit never becomes (15.15–15.16).**

* **Never changes:** private by default, no injection or admin, featherweight when idle, the island is the hero.
* **Never becomes:**
  * a shell replacement;
  * a taskbar patcher;
  * a wallpaper engine;
  * an ad or affiliate surface;
  * an account-based service.

## 16. Becoming the leading Windows Dynamic Island

**What "number one" means (16.02–16.03).** Pick measurable signs:

* winget and Store installs per month;
* **30-day retention** (unknowable without telemetry — use opt-in surveys and the share of issues from returning users);
* independent recommendations (articles and threads you didn't post);
* the rating in the Microsoft Store once listed.

Stars and views are vanity (**82.14**).

**The market (16.04–16.10) [Measured, 3 Dec 2026, your PC].** The hands-on ranking was:

1. Crest Island
2. Smart Notch
3. NotchX
4. WinOrbit — 2nd–3rd after the correction for its tabs
5. Nova Island
6. Gili
7. FluentFlyout

* **Design:** Crest and Smart Notch.
* **Lightness:** Nova Island, about 13 MB vs WinOrbit's ~240 MB private bytes.
* **Privacy and test depth:** WinOrbit.

**Why people pay, trust or leave (16.11–16.14) [C, from Reddit/forums in ROADMAP.md].**

* **Why people pay:** polish, support, a signed installer, "it just works". Free rivals with SmartScreen warnings lose trust immediately.
* **Why people trust:** signed binaries, a Store listing, a visible maintainer, an honest changelog.
* **Why people abandon** (the most common complaints):
  * RAM and CPU use;
  * covering fullscreen apps;
  * stealing focus;
  * breaking on multi-monitor or high DPI;
  * Defender/SmartScreen flags.

**Unmet needs (16.15).**

* Reliable multi-monitor support.
* A signed and trusted install.
* Low RAM.
* Proper laptop support.
* Native notifications.
* None of the rivals is both pretty and light.

**Unique advantage (16.16–16.22).**

* WinOrbit's defensible edge is **trust plus looks together**: open source, zero network by default, an audit ledger, tests, no injection, and the liquid lens.
* Features get copied within weeks. **Trust and quality habits don't.**
* What stops a better WinOrbit from becoming popular (16.20): no signing, no Store listing, a long README, one maintainer, an AI-written stigma (see §81.12).

**Is it comparable to premium apps? (16.18–16.19) [Challenge].** It is visually comparable. Reliability on hardware you don't own is **unproven**. Quality alone does not win markets — distribution and trust are equal partners.

## 17. Competitors one by one

The detailed notes are in the git-excluded `Notes and Inspiration and Competetors/competitor-test-2026-12.md`.

* **NotchPixel and VoxelVerse (17.01–17.07)** appear only in your reels; they were not in the installable set on 3 Dec. Treat their visuals as concept references (grade D) until a build is tested.
  * The VoxelVerse-style kinetic lyrics are typically After Effects or Rive edits.
  * Real-time equivalents need word-timed lyrics (see §29), which are rarely available.
* **Apple's Dynamic Island (17.08–17.10).**
  * **Carry over:**
    * one shape that morphs (it never pops a new window);
    * continuity of position;
    * spring motion;
    * hierarchy (compact → minimal → expanded);
    * activities that end themselves.
  * **Don't carry over (17.10):**
    * a notch-sized target at the top centre, which conflicts with maximised windows' title bars and with mouse travel;
    * touch-first long-press;
    * always-on presence for low-value info.
  * On Windows, hover intent and keyboard access matter more than tap.
* **Rainmeter (17.11):** a huge community skin ecosystem built on a simple, text-based, shareable format. WinOrbit's desktop sets are the right analogue; keep that format stable.
* **Wallpaper Engine and Lively (17.12):** they pause when covered or fullscreen and on battery. WinOrbit already defers to them for wallpaper — correct.
* **Lite Wallpaper (17.13, 47.x):** narrow scope, native code, pausing aggressively. See §47.
* **Launchers (17.14):** Flow Launcher and PowerToys Run win on plugins and fuzzy search. WinOrbit's launcher should stay a convenience, not a competitor.
* **Volume and media apps (17.15):** EarTrumpet (per-app volume) and FluentFlyout/ModernFlyouts (flyouts). WinOrbit already covers per-app volume.
* **Wabi (17.16):** a concept or brand reference: strong product videos, one accent, lots of space.
* **Sentient OS (17.17):** local-first, which matches WinOrbit's privacy stance.
* **Widget dashboards (17.18):** the strict grid and one type scale are what make them feel designed.
* **Are these the right competitors? (17.20) [Challenge].** Instagram showed you concepts. The real competitors are the installable apps in the 21-app test, plus FluentFlyout and EarTrumpet for single features, plus Windows' own Widgets panel and flyouts.
* **Testing rivals fairly (17.21).** Use the same PC, the same wallpaper, and:
  * a fresh start;
  * 5 min idle;
  * a media-playing scenario;
  * private bytes plus CPU from `tools/bench.ps1`;
  * screenshots in dark and light;
  * a check for network connections.
* **Distinct identity (17.22).** One signature motion (the liquid lens and droplet split), one accent behaviour (wallpaper-matched) and one type system. Say no to copying a rival's signature look.

## 18. Real users, not assumptions

* **Audience (18.01–18.04) [Inference].** The likely core is students and young desktop-customisation fans with gaming PCs, aged 14–25, who discover apps through Reels, TikTok and r/Windows11. They want **aesthetics first, function second**. Gamers are a secondary audience and need the zero-cost-in-games promise.
* **Usage (18.05–18.07).**
  * Islands are glanced at constantly but clicked rarely.
  * Useful activities: media, timers, charging, AirPods-style device battery, calls and mic use, downloads.
  * Annoying activities: every lock key, every Wi-Fi blip, anything that repeats.
* **Space and options (18.08–18.10).**
  * Keep the resting capsule under about 200×36 px at 100 % scaling.
  * Most users never open advanced settings. Ship a great default plus three or four presets, and keep power options behind "More".
* **Research without telemetry (18.13–18.14).**
  * An opt-in survey link in About.
  * A Discussions board.
  * A beta channel.
  * A "Report a bug" button that pre-fills system info locally (already exists).
  * Watching how strangers use it in videos about WinOrbit.
* **Your taste vs the audience (18.15–18.16) [Challenge].** WinOrbit currently reflects one person's taste (yours). That is fine for a launch, but test it: post two variants and see which people pick. Novelty fades in days. What keeps people is usefulness — media control, timers and the shelf — plus the app never getting in the way.
* **Daily use and first-hour uninstalls (18.17–18.18).**
  * **Daily use:** media, quick toggles, timers/focus, the clipboard and shelf, notifications.
  * **Uninstall within the first hour:** a SmartScreen scare, the island covering a game or video, high RAM shown in Task Manager, focus stealing, an ugly first look on a light wallpaper, a crash.

## 19. Feature bloat and discipline

**How many features, and the admission test (19.01–19.04).** There is no magic number. A feature joins WinOrbit only if it:

1. serves the island or desktop-looks identity;
2. costs **0 % CPU and ~0 MB when off** (lazy-loaded);
3. has its own switch;
4. has tests for its logic;
5. has been used by you for a week.

Rare edge cases deserve handling (no crash) but not features.

**Optional modules (19.05–19.06).** WinOrbit already lazy-creates most subsystems (`Hub.GameBar => _gameBar ??= new()`). Keep that pattern: anything optional is created only when switched on, and released when switched off.

**Removing features (19.07).** Hide first, with a setting to bring the feature back. Then remove it in the next major version with a release note. Old settings files must still load (AGENTS.md).

**Experiments (19.08).** Put them behind an `Experimental` group that is off by default and labelled. Never put a placeholder in a stable release (AGENTS.md).

**When to say no (19.09).** Reject a feature if:

* it needs injection or admin rights;
* it duplicates a dedicated app that does it better;
* it costs resources when off;
* it can't be tested on hardware you own.

**AI assistant, radio, desktop tools (19.10–19.12) [Challenge].**

* **AI chat:** it is already built and opt-in. It is not core — keep it off by default and never let it grow.
* **Live radio:** licensing, streams and network access all go against WinOrbit's principles. **Reject.**
* **Desktop tools:** they conflict with minimalism only if they're visible by default. Keep them out of the default view.

**Polish before more features (19.13–19.16).**

* When users ask for more, they often mean "what you have doesn't fit my case" (multi-monitor, laptop). Fix reach before adding features.
* **Refine these first (19.14):** multi-monitor/DPI, notifications, memory, first-run, the README.
* **Feature-complete (19.15)** means: every core feature works on the hardware matrix (§62), meets its budget (§43), and is documented. After that, mostly maintenance.
* **Feeling of progress (19.16) [Challenge].** Shipping features feels like progress. The December list added 9 features in one week, and the hardware test matrix is still empty. That is the pattern to break.
