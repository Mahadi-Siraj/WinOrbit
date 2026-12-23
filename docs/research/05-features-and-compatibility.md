# Parts IX–X: existing features under question, Windows compatibility, reliability

Answers to topics 48–59. Labels and sources are explained in [README.md](README.md).

---

## 48. Media player integration

**How it works (48.01–48.03) [Measured].**

* WinOrbit uses Windows' media session API (`GlobalSystemMediaTransportControls`, "GSMTC"). Spotify, the Apple Music app, browsers, the Media Player app and anything else that publishes to Windows' media overlay work through it.
* Classic players that publish nothing (VLC, foobar2000, Winamp, PotPlayer, MPC, mpv) are read from their **window titles** (`Services/WindowPlayers.cs`). That is fragile: it depends on the player's title format and can't seek.

**Which session wins (48.02–48.04).**

* GSMTC reports a "current session" that Windows picks.
* Better rule: prefer the session that is **playing**; if several play, the most recently started; let the user pin a preferred app.
* **Stale sessions:**
  * Time out "paused" sessions after N minutes.
  * Drop sessions whose app process exited.
  * A position that hasn't moved for longer than the track while "playing" means stale.

**Bad metadata and artwork (48.05–48.07).**

* Normalise "Artist - Title" in browsers (YouTube puts both in the title). Strip "(Official Video)" and similar.
* Missing art: use the app icon on a tinted backdrop.
* Huge art: decode at display size.

**Classic players (48.08–48.10, 48.15) [Challenge].**

* foobar2000 and MPC-BE can publish to GSMTC with a setting or plugin. VLC 3 does not; VLC 4 should.
* The README's "works with VLC, foobar2000…" means **title reading only**, with no seek, which the docs should say plainly. (Since 23 Dec 2026 VLC is the exception: its place is read from its seek slider, and it can be controlled.)
* Unsupported controls should be **hidden**, not left as dead buttons. GSMTC's `PlaybackInfo.Controls` says which controls are enabled.
* The player claims cover more than was tested. The test report lists which players were actually tried; keep a matrix.

**Position, seek, recovery (48.11–48.13).**

* GSMTC gives the position plus a last-updated time, so interpolate between updates (already done).
* Verify seeks by reading the position back after 500 ms.
* After a player crash, GSMTC removes the session, so re-subscribe on `SessionsChanged`.

**What counts as music (48.14).** Ads, podcasts and browser videos all look the same in GSMTC (`PlaybackType` is often "Music" for anything). Use duration and the app as hints, and let the user mute an app from the island.

**One media abstraction (48.16).** `MediaService` should own one `NowPlaying` model. GSMTC and the window-title readers are just providers feeding it. That is largely the design already.

## 49. Control Centre and Windows system controls

**Which tiles are real switches (49.01–49.03, 49.08, 49.16) [Measured].**

| Tile | API | Documented? |
|---|---|---|
| Volume, mute, per-app volume | Core Audio | Yes |
| Microphone mute | Core Audio | Yes |
| Default output device | `IPolicyConfig` COM | **No** — undocumented, stable since Windows 7, used by EarTrumpet and SoundSwitch |
| Wi-Fi and Bluetooth | `Windows.Devices.Radios` | Yes |
| Airplane mode | Opens Settings | Shortcut |
| Brightness (laptop) | WMI `WmiMonitorBrightnessMethods` | Yes |
| Brightness (external monitors) | DDC/CI (`dxva2` `SetVCPFeature`) | Yes, but monitor-dependent |
| Night light | Writes the `CloudStore` registry blob | **No** — undocumented, format may change |
| Energy Saver | `PowerManager` read, settings for write | Partly |
| Do Not Disturb | Windows has no public API for it; opens Settings or uses Focus | Shortcut |
| Dark mode | `AppsUseLightTheme` registry | Documented-ish |

* **[Challenge] "Twelve functional tiles".** Several of the 12 tiles open Settings instead of switching anything, so "twelve functional tiles" overstates it. Mark shortcut tiles with a small ↗ arrow and say so in the docs (49.08, 49.16).

**When Windows changes undocumented behaviour (49.04–49.06).**

* Night light already backs up the original blob (`backups\nightlight-state.bin`).
* If the blob format check fails, fall back to opening Settings — fail safe, never write a blob that wasn't understood.
* For any undocumented API: a feature test at start-up, then disable the feature on failure and log it.

**Permissions and policies (49.07).** In managed or enterprise PCs, radios and settings may be blocked by policy. Treat access-denied as "unavailable" and grey the tile out with a reason.

**Wi-Fi, Bluetooth and device state (49.09–49.11).**

* Verify a toggle by reading the state back after the change event, never assuming it worked.
* Disconnected audio device: Core Audio fires `OnDeviceStateChanged`, so refresh the list.
* Per-app volume for inactive apps: sessions linger, so show only active ones plus recently active ones (≤ 30 s).

**External monitors (49.12–49.14).**

* DDC/CI works on most external monitors over DisplayPort and HDMI. Some disable it in their own OSD; docks and KVMs often break it.
* Show "Brightness control not supported by this monitor" instead of a dead slider.
* Profiles that changed brightness should restore the previous value when the profile ends (already backed up).

**Without unsupported internals (49.17).** Yes: drop Night light and the default-device switch to "open Settings" in a strict mode. Better to keep them, with the fail-safe checks above.

## 50. Live activities and notifications

**Which activities, and how often (50.01–50.07).**

* **Priority:** see §25.08.
* **Lock keys:** show caps lock only (the common mistake). Num and Scroll are off by default.
* **Network:** a disconnect shows only after 5 s without a connection, ignoring momentary drops.
* **Bluetooth:** debounce connect/disconnect flaps within 10 s.
* **Bluetooth battery:**
  * Comes from the GATT Battery Service or Windows' device property. Accuracy is often in 10 % steps, and some headsets report nothing.
  * Untested with real headsets (README).
* **USB:** show the friendly device name from SetupAPI or the PnP device property, never the device ID.
* **Charging vs low battery:** charging cancels a low-battery card.

**Downloads and screenshots (50.08–50.10).**

* A download is done when a file in Downloads stops changing and no `.crdownload`, `.part` or `.tmp` sibling remains. That is already the approach; temp files are ignored.
* Screenshots: only new image files in the Screenshots folder.

**Suppression, flooding, history (50.11–50.14).**

* Users need per-app suppression for notifications, and per-type for activities (exists).
* **Flooding:** at most one card per source per 3 s. Merge bursts ("3 new messages").
* **Accessibility:** announce cards through UI Automation live regions (`AutomationProperties.LiveSetting="Polite"`) so screen readers speak them.
* **History:** a small in-memory list (last 20), cleared on quit, matching the clipboard's privacy model.

**Windows notifications (50.15–50.16) [B + Measured].**

* WinOrbit 2.1 reads them with `UserNotificationListener` after the user allows it in Settings › Privacy › Notifications.
* Microsoft documents notification APIs as needing **package identity** (the MSIX or Store build, or a sparse package). WinOrbit checks `GetAccessStatus` and degrades gracefully.
* **Must test:** does the listener work in the **unpackaged** Inno build? If it doesn't, the docs must say "Store/MSIX build only".
* **[Challenge] Privacy cost.** Reading other apps' notifications is the most privacy-sensitive feature WinOrbit has. Keep it off by default, in memory only, with a per-app allow-list. Never log notification content.

## 51. Widgets

**Which widgets earn their place (51.01–51.03) [Inference].**

* **Daily-useful:** clock, media, calendar, system monitor, weather, notes/tasks, battery (laptops).
* **Decorative:** most clock variants, quotes, eyes.
* Consolidate the clock variants into **one clock widget with styles** — it already is one widget with many styles.

**Sizes and the grid (51.04–51.07).**

* Four sizes is right (S/M/L/wide).
* A 160 px grid **at 100 %** scales with DPI in WPF. Store positions as a share of the screen (already done for sets), so mixed resolutions keep layouts.
* Re-validate positions on `WM_DISPLAYCHANGE` and `WM_DPICHANGED`, clamping onto a visible monitor.

**Readability, snapping, desktop behaviour (51.08–51.12).**

* **Bare widgets on live wallpapers:** sample the backdrop under each widget every few seconds (not per frame) and flip the ink colour, with hysteresis so it doesn't flicker.
* **Snapping:** snap to the grid and to other widgets' edges within 8 px. Alt disables snapping.
* **Desktop icons:** offer "avoid icons" by reading icon positions (`SysListView32` of the desktop — read-only, no injection: `LVM_GETITEMPOSITION` needs cross-process memory, so treat it as an experiment) or simply let the user place widgets.
* **Show Desktop (Win+D):** widgets parented to the desktop layer stay visible; topmost ones minimise. Choose "desktop layer" for widgets.
* **Virtual desktops:** desktop-layer windows appear on all desktops. That's the expected behaviour for widgets.

**Update rates and sharing (51.13–51.15).**

* Update rates: clock on the minute boundary; system monitor 1.5 s while visible; weather 30–60 min; drive space 5 min.
* System widgets **already share** one sampler — keep it that way.
* A missing background file falls back to glass with a note.

**Clock styles and custom widgets (51.16–51.18) [Challenge].**

* Seventeen clock styles are maintainable only as data (fonts, sizes, layouts) over one renderer. Retire any style nobody picks, using opt-in feedback.
* Custom widgets: through desktop sets and the plugin pipe (§55), not a scripting engine.

**Rainmeter and growth (51.19–51.20).**

* Rainmeter integration (manager, read-only `.ini` library) gives power users endless widgets without WinOrbit building them. That's the right split.
* To stay light as widgets multiply, every widget follows the same rules: hidden means no timers; shared samplers; decoded-at-size images.

## 52. Launcher, clipboard, file shelf

**Is the launcher good enough to replace others? (52.01) [Challenge].** Not vs Flow Launcher or PowerToys Run for power users, and it doesn't need to be. It should be **fast and correct for apps, settings and calculations**.

**Indexing (52.02–52.06).**

* Index `shell:AppsFolder` plus Recent (already done).
* Rank with fuzzy matching on word starts and acronyms, plus a frequency boost (decayed over about 30 days).
* Tolerate typos with Damerau–Levenshtein distance ≤ 1 for queries of 4+ letters.
* Refresh on `SHChangeNotify` or on launcher open (cheap).

**Shortcuts (52.07).** Detect a conflict when `RegisterHotKey` fails, and show "this shortcut is used by another app".

**Calculator safety (52.08) [Measured].** `Launcher/Calculator.cs` has its own `TryEvaluate`. Confirm it is a real parser (tokens → shunting-yard), not `DataTable.Compute` or script evaluation; the code suggests a custom parser. Fuzz it with random input in a unit test: no exceptions, no hangs, and a length limit.

**Natural-language commands (52.09–52.10).** "timer 5m", "remind me at 5pm" (`TimerCommand`, `ReminderCommand`): accept only clear patterns. If a command is ambiguous, show what it understood ("Timer for 5 minutes?") as a choice. Never guess silently.

**Clipboard history (52.11–52.15) [Measured].**

* **Memory-only** history (last 40 items) is right.
* Password managers are excluded through `ExcludeClipboardContentFromMonitorProcessing` and `CanIncludeInClipboardHistory`, the same flags Windows honours. That is reliable **only** for managers that set them; most major ones do.
* Also skip content that looks like a secret (strings like `sk-…`, `ghp_…` or a JWT), and clear history on lock (`WTS_SESSION_LOCK`).
* Cap items at about 1 MB of text and images at display-thumbnail size.

**File shelf (52.16–52.20).**

* The shelf stores **references** (copy/link only, never move — already the design).
* Show missing files as "moved or deleted" and remove them on click.
* Network paths: don't thumbnail them synchronously, as they can hang. Use async with a timeout.
* **Executables:** dropping an `.exe` or script onto the shelf must never run it. Opening goes through `ShellExecute`, with Windows' own "Mark of the Web" warnings intact.
* **[Challenge] Are clipboard and shelf worth their risk?** They are among the most-used features in rival apps (§16), so keep them, with the safeguards above.

## 53. Calendar, weather, productivity

**Calendar import (53.01–53.04) [Measured: `Services/IcsImport.cs` — hand-written].** RRULE, EXDATE, RECURRENCE-ID and time zones are where hand-written `.ics` parsers fail. Test cases needed:

* weekly with BYDAY;
* monthly on "2nd Tuesday";
* an EXDATE;
* a moved instance (RECURRENCE-ID);
* `TZID` with a DST change;
* all-day events;
* UNTIL vs COUNT.

Deduplicate events on re-import by UID plus RECURRENCE-ID.

**Timing across sleep and clock changes (53.05–53.07).**

* Store reminders as absolute UTC times. On resume, fire missed ones with "(missed at 3:00)".
* Timers: measure with a monotonic clock (`Stopwatch`), not `DateTime.Now`, so clock changes don't break them. Focus, Countdown and Stopwatch should share one `TimerService` (they do).

**Weather (53.08–53.12) [Measured].**

* WinOrbit uses **Open-Meteo**: free, no key, no account.
* Location is a **city the user types**, sent to Open-Meteo's geocoding. No IP lookup, no GPS — the most private option.
* Show "Updated 40 min ago" and grey the reading out after 3 h.
* Cache the last forecast. Offline, show the cached one with its age. Refresh 30–60 min only while visible.

**Notes and tasks (53.13–53.14).**

* Tasks and notes live in `data.json`: atomic writes (temp file plus replace) and a rolling backup (keep the last 3).
* Integrating with Outlook or To Do needs accounts and network access, against WinOrbit's principles, so skip it.

**Ecosystem or companion? (53.15–53.16) [Challenge].** Stay a **companion**. A productivity tool earns its place only if it is faster than the alternative for a 5-second task (quick timer, quick note).

## 54. New feature ideas from the research

**Islamic prayer times (54.01–54.04).**

* **Fits well:** offline, no network needed, low cost, and a real audience.
* Calculate locally with standard astronomical formulas and selectable methods: Umm al-Qura, MWL, ISNA, Egyptian, Karachi; Hanafi/Shafi'i Asr; high-latitude rules.
* The location is the same typed city as weather, or lat/long typed in, so it works fully offline.
* Notifications respect fullscreen and focus mode, and queue, with an option to always show.
* **Verdict:** adapt. Worth building as an optional live activity.

**Live radio (54.05–54.06).** Network streams, licensing (stations' terms), always-on network. **Reject** (§19.11).

**AI usage tracker (54.07–54.09) [Measured].** It is built and reads **Claude Code's local session files** only. No account, no network. Anthropic publishes no official consumer API for plan usage. If the file format changes, show "Couldn't read usage", never a guess.

**Device batteries (54.10–54.11).**

* Logitech and other vendors' battery levels need their own software (G HUB, Options+), not public APIs.
* Bluetooth LE Battery Service works for many devices without vendor software. HID++ (Logitech) is undocumented and vendor-specific. **Defer.**

**AI assistant (54.12–54.14) [Measured].**

* Built, opt-in. It supports local models (Ollama, LM Studio on `127.0.0.1`) and OpenAI-compatible or other APIs with the user's own key.
* Local first is the right default for privacy. Remote models send prompts to a third party (listed in PRIVACY.md).
* Resource cost is near zero in WinOrbit (the model runs in Ollama), but Ollama itself uses GBs.

**Wallpaper engine (54.15–54.16).** **Reject.** Wallpaper Engine and Lively do it well; WinOrbit integrates with them.

**Screen glow and ambient light (54.17–54.18).**

* An edge glow following the album colour is a cheap topmost click-through window.
* It must stay off in fullscreen apps, under Reduced Motion and on HDR (washed-out colours).
* **Verdict:** defer, low priority.

**Which ideas contradict the principles, and which become integrations (54.19–54.20).** Radio (network by default) and any wallpaper engine (bloat) contradict them. AI chat and the AI usage meter stay optional integrations, off by default.

## 55. Plugins and extensibility

**Should plugins exist, and what can they do? (55.01–55.04) [Measured].**

* WinOrbit's extension point is the **local named pipe** (`Services/IslandPipe.cs`). Local scripts and coding agents send *activity messages*: title, progress, icon, buttons that call back.
* That is the right model: **plugins run in their own process**, so a bad plugin can't crash or slow WinOrbit.
* **No in-process plugins, no arbitrary code inside WinOrbit, no DLL loading.**

**Safety (55.05–55.09).**

* **Sandbox:** the process boundary plus a strict message schema.
* **Pipe security:**
  * ACL'd to the current user only (`PipeSecurity` with the user's SID);
  * a message size limit (e.g. 64 KB);
  * a rate limit (e.g. 20 messages/s per connection);
  * unknown fields ignored;
  * icons drawn only from a built-in set or a local file path, never URLs.
* **Permissions:** pipe clients can only show activities. They can never read data back, except their own button clicks.
* **Version handshake:** incompatible clients get a version error, never a crash.

**Marketplace (55.10).** No marketplace. A documented message format plus example scripts in the repo is enough.

**Coding agents (55.11–55.17).**

* The Claude Code and Codex hooks (`--agent claude`) post status through the pipe.
* Verify independently with a test harness that sends recorded hook payloads.
* Several sessions show as separate activities keyed by session ID.
* A session is stale after N minutes without an update, or when its process is gone.
* Status only, plus "open the terminal" — never "approve" actions from the island (security).
* Local clients are authenticated by being the same user (the ACL); there's no secret needed.
* Malformed messages: reject and log once per minute, never per message.

**Smallest safe extension system (55.18–55.19).** A plugin ecosystem **would** compromise the light, private and reliable identity if plugins ran inside WinOrbit. The pipe model doesn't. The smallest safe system is the current pipe plus a published schema, rate limits and per-user ACL.

---

## 56. Windows versions

**Which versions are supported (56.01–56.02) [Challenge].**

* The README says "Windows 10 & 11". The target framework allows Windows 10 2004 (19041)+.
* **Nothing has been tested on Windows 10 hardware.**
* Windows 10 left mainstream support on 14 Oct 2025. Consumer ESU (free extended security updates) now runs to **12 Oct 2027** ([Tom's Hardware](https://tomshardware.com/software/windows/microsoft-extends-free-windows-10-security-updates-for-a-second-year), [BleepingComputer](https://bleepingcomputer.com/news/microsoft/microsoft-quietly-extends-free-windows-10-esu-support-to-october-2027)). Windows 10 still has about 26–28 % of Windows installs (StatCounter, mid/late 2026).
* **Recommendation:** say "Windows 11 (tested); Windows 10 22H2 (best effort, untested)" until someone reports results or you test in a VM.

**What differs between 10 and 11 (56.03–56.05).**

* Mica and Acrylic backdrops and rounded corners (`DWMWA_WINDOW_CORNER_PREFERENCE`) are Windows 11-only.
* Segoe UI Variable and Segoe Fluent Icons ship with Windows 11; Windows 10 falls back to Segoe MDL2 Assets.
* Process loopback audio and some Windows Graphics Capture options (`IsBorderRequired`) are Windows 11-only.
* Guard each with an OS version check, and degrade gracefully.

**Editions, Insider, updates, enterprise (56.06–56.13).**

* Home and Pro behave the same for WinOrbit.
* Insider builds: best effort. You run build 26300, which **is** an Insider/Canary-range build, so your own testing is on a future Windows, not the one most users have. Test on a stable release too.
* After monthly updates, run a 10-minute smoke checklist (§64).
* Enterprise: Group Policy can block radios, the registry and the Store. Treat failures as "unavailable".
* No admin rights needed (by design).

**ARM64 (56.14–56.15).** About 1–2 % of Windows PCs (Snapdragon X laptops). x64 emulation (Prism) works but costs about 20–40 % more CPU and start-up time. A native ARM64 build is just `-r win-arm64`, but it can't be tested without hardware. Publish it labelled "untested" only if someone asks.

**Unsupported setups and the cost of reach (56.16–56.17).** List unsupported configurations in the user guide (Windows Server, Windows 10 before 2004, RDP sessions where glass is disabled). Wide compatibility **is** worth it for Windows 10 (a quarter of users) but not for older versions.

## 57. Multiple monitors, scaling, unusual setups

**Has this been tested? (57.01, 57.17) [Challenge].** No — not tested on multiple monitors. The code handles monitors (the game bar places itself on the second monitor in unit tests, and positions are stored as shares of the screen), but behaviour on real multi-monitor, mixed-DPI hardware is unknown. A quick check found no `SystemParameters.PrimaryScreen*` calls in `src/`, which is a good sign. Real hardware is still the only proof.

**Which monitor the island uses (57.02–57.03).** Default: the primary monitor. Options: the monitor with the active window, or a fixed monitor. Avoid an island on every monitor (doubles the cost), unless asked. Moving between monitors: animate out on one and in on the other, never slide across the gap.

**DPI, rotation, resolution (57.04–57.11).**

* WinOrbit is **Per-Monitor V2 DPI-aware** (`app.manifest` says so).
* Convert between physical and logical pixels per monitor.
* Re-layout on `WM_DPICHANGED`.
* Portrait monitors: the island stays top-centre; widgets re-clamp.
* Ultrawide: offer the left or right edge.
* 4K and 125–200 % scaling: test at each.
* Remember layouts per monitor combination (keyed by monitor IDs plus resolution). That is a nice-to-have.

**Refresh rates, capture, remote desktop, docking (57.12–57.16).**

* Each monitor's refresh rate is handled by DWM.
* Live glass captures only the monitor the island is on.
* RDP: hardware acceleration is often off, so use static glass and don't capture.
* Dock/undock: treat it as monitors changing and re-validate everything.
* A DisplayPort monitor asleep **looks like** disconnected to Windows. Debounce layout changes for 3 s, so waking a monitor doesn't scramble widgets.

**Test matrix (57.18).**

| Monitors | Scaling | Refresh |
|---|---|---|
| 1 | 100 % | 60 Hz |
| 1 | 150 % | 144 Hz |
| 2 | mixed DPI | — |
| 2 | portrait + landscape | — |
| ultrawide | — | — |
| laptop + external | — | — |
| RDP session | — | — |

Beta testers cover what you don't own (§62).

## 58. Laptops

**Everything laptop-specific is untested (58.01–58.14) [Challenge].** There is no laptop in the test setup.

**Battery reporting (58.02–58.04).**

* Battery status uses `GetSystemPowerStatus` plus `Battery.AggregateBattery`. Multiple batteries are aggregated by Windows.
* Battery health (design vs full-charge capacity) is available through `powercfg /batteryreport` or WMI `BatteryFullChargedCapacity`. It is nice-to-have.

**Hardware (58.05–58.07).** Brightness, hybrid GPUs and touch screens all need a real laptop — see §41.05, §25.15.

**Lid, standby, docking (58.08–58.11).**

* Lid closed and modern standby: on `PBT_APMSUSPEND` or the display turning off, stop all timers.
* Modern standby can wake the app briefly ("connected standby"), so make sure nothing renders during those wakes.
* Docking: §57.
* Rapid AC/battery flips: debounce by 5 s.

**Wakes and drain (58.12–58.13).**

* Never use wake timers (`SetWaitableTimer` with resume). WinOrbit doesn't.
* Measure battery drain with `powercfg /batteryreport` over identical sessions, with and without WinOrbit, and with `powercfg /sleepstudy`.

**Recommendation.** Recruit 2–3 laptop beta testers (a friend's laptop is enough to start) before advertising laptop features.

## 59. Failure scenarios

| # | Scenario | What should happen | Tested? |
|---|---|---|---|
| 59.01 | Launch before Windows services are ready (auto-start) | Retry failed services after 5–30 s; the island must appear regardless | Partly (start-up has retries) |
| 59.02 | Explorer restarts | Listen for `TaskbarCreated` and re-register the tray icon, app bar and positions | Check |
| 59.03 | GPU driver crash | WPF recreates its device. Live glass must recreate D3D (§40) | No |
| 59.04 | Very low RAM | Drop caches, turn off live glass | No |
| 59.05 | Disk full | Settings save fails, so keep the old file (atomic write) and show a warning | Check that writes are atomic |
| 59.06 | Corrupt settings file | Load defaults, keep `settings.json.bad`, tell the user | Fixtures test old files; corrupt-file test needed |
| 59.07 | Update interrupted | Inno is transactional-ish; MSIX is atomic | Rely on installer |
| 59.08 | Two instances | A single-instance mutex exists (`WinOrbit.SingleInstance.v1`); the second instance signals the first and exits | Yes |
| 59.09 | Two Windows users | A named mutex without a prefix lives in the user's own session namespace, so each signed-in user gets one instance | Likely fine; test with fast user switching |
| 59.10 | Permissions change | Treat as "unavailable" | — |
| 59.11–12 | Clock moves backwards / time zone change | Monotonic timers; re-render the clock on `WM_TIMECHANGE` | Check |
| 59.13 | Monitor unplugged mid-animation | Cancel the animation, re-place the island | No |
| 59.14 | Device flapping | Debounce (exists) | Partly |
| 59.15 | Online service gone forever | Feature shows "unavailable"; nothing else breaks | Design |
| 59.16 | Windows refuses a system action | Read the state back, show the real state | Partly |
| 59.17 | Thousands of pipe messages | Rate limit (§55) | Check |
| 59.18 | Invalid or extreme theme values | Clamp everything on load (opacity 0–1, blur 0–100, radius 0–64) | Partly (TextColour fallback) |
| 59.19 | Rapid open/close of everything | Stress test (§38.15) | No |
| 59.20 | Weeks of uptime | Soak test (§45.17) | No |

**Recovery, safe mode, resetting (59.21–59.23).**

* **Safe mode:** a `--safe` switch plus automatic safe mode after 2 failed starts. It starts with the default theme, no live glass, no plugins, no optional features, and shows a banner with "Reset settings" / "Try normal start".
* **Reset without losing data:** keep the reset scoped. "Reset appearance" leaves notes and tasks alone; `data.json` is a separate file — keep it that way.

**What has never been tested (59.24) [Challenge].**

* GPU driver reset.
* Disk full.
* Corrupt settings.
* Multi-user.
* Monitor hot-unplug.
* Multi-week uptime.
* Sleep/resume on a laptop.

Turn these into a checklist and test them in a VM where possible (§62.07).
