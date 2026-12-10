---
name: winorbit-verify
description: Check a finished WinOrbit change against the definition of done (build, tests, docs, screenshots, measurements) and write the done report. Use before saying any WinOrbit task is finished, or when the owner asks "is it done?", "did you test it?" or "verify".
---

# Verify a WinOrbit change

Follow `docs/PLAYBOOK.md` › Definition of done. Do every step; don't skip one because it "probably" passes.

1. **Scope.**
   * Run `git status` and `git diff --stat`.
   * List every changed file with a one-line reason.
   * Flag anything changed that the task didn't ask for.
   * Flag deleted lines that removed a check, a fallback or a test.
2. **Build and test.** First run `Get-Process WinOrbit -ErrorAction SilentlyContinue | Stop-Process` (only if the build would be locked, and say so). Then:
   * `dotnet build WinOrbit.sln`: record the warning count and compare it with before, if known.
   * `dotnet test tests\WinOrbit.Tests`: record the passed, failed and skipped counts.
3. **Tests for the change.**
   * New decision logic must be in an `internal static` function with tests.
   * A bug fix needs a test that would have failed before the fix.
   * If a test is missing, write it now.
4. **Rules.** Check the diff against AGENTS.md:
   * P/Invoke only in `Interop/Native.cs`.
   * No network outside `Services/Network.cs`.
   * New settings have safe defaults, and old settings files still load.
   * Island changes work on all four edges, every shape and with Reduced Motion.
5. **Docs.**
   * User-visible change → `docs/USER-GUIDE.md` is updated.
   * Anything that goes online → `docs/PRIVACY.md` is updated.
   * README claims touched → still true.
6. **Looks.** If anything visual changed, run the `winorbit-ui-check` skill and send the screenshots.
7. **Cost.** If start-up, idle, rendering, timers or memory could change, run the `winorbit-measure` skill and compare with the baseline.
8. **Done report** (final message, plain words):
   * what changed and why;
   * the commands run, with their results (numbers);
   * what was looked at (images sent);
   * what was measured (before → after);
   * **what was not tested and why** (laptop, multi-monitor, Windows 10, other GPUs, touch…);
   * how to undo it.

**Words.**

* Say "ran", "measured" or "looked at" only for things that happened in this session.
* Otherwise say "inspected" or "expect".
* Never call a placeholder finished, and never call a build signed.
* Do not commit or push. Ask the owner.
