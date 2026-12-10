---
name: winorbit-feature
description: Build a new WinOrbit feature or a user-visible change from idea to verified done, through WinOrbit's own gates (admission test, plan, tests first, Microsoft docs check, screenshots, measurement, docs). Use when the owner asks for a new feature, island activity, widget, setting or tab, or a change users will see.
---

# Build a WinOrbit feature

This is the WinOrbit-specific path. The general Superpowers skills (brainstorming, writing-plans, test-driven-development, verification-before-completion) still apply. This adds WinOrbit's gates in the right order.

1. **Admission.**
   * Check the idea against `docs/PLAYBOOK.md` › Feature admission test.
   * If it fails a point, tell the owner in one line which point and why, and recommend a smaller version or a no.
   * If the owner's request is vague, ask at most 1–2 questions, each with your recommendation, then proceed.
2. **Recipe.** Read the matching recipe in `docs/DEVELOPER-GUIDE.md`: live activity, island tab or setting. Follow the existing patterns. Don't invent a parallel system.
3. **Task card.** Write the playbook's task template:
   * the goal;
   * measurable acceptance criteria;
   * what must not change;
   * the evidence you will return;
   * what is out of scope.

   Show it to the owner only if the scope is large or a product choice is open; otherwise keep going.
4. **Windows APIs.** Look up every new Windows API with the `microsoft-docs` tools before using it. Record:
   * the signature;
   * the minimum build;
   * whether it needs package identity or admin rights.

   If it needs admin rights or injection, stop: WinOrbit doesn't do that.
5. **Tests first.**
   * Put the decision logic in `internal static` functions.
   * Write failing unit tests for the acceptance criteria and edge cases: empty, huge, malformed, all four edges, Reduced Motion.
   * Then implement until they pass.
6. **Settings.** New options go in `Core/Models.cs` with safe defaults.
   * Anything that goes online is off by default, routed through `Services/Network.cs`, and listed in `docs/PRIVACY.md`.
   * Add a fixture test if the settings shape changed.
7. **Build it.**
   * Keep the change small and in the existing files' style.
   * Do no work while the feature is off or hidden.
8. **Look at it.** Run the `winorbit-ui-check` skill: dark and light, the affected edges and shapes, long text, Reduced Motion. Fix anything that looks generic, cramped or low-contrast.
9. **Cost.** If it adds timers, rendering, capture or memory, run the `winorbit-measure` skill before and after.
10. **Review.** For anything beyond a small change, run a fresh-context review: the `pr-review-toolkit` agents (code-reviewer, silent-failure-hunter, pr-test-analyzer) or `/code-review`. Fix real findings.
11. **Docs.** Update `docs/USER-GUIDE.md`, plus `docs/PRIVACY.md` if it goes online and the release notes draft if it's user-visible.
12. **Finish.** Run the `winorbit-verify` skill and send its done report. Don't commit or push; ask the owner.
