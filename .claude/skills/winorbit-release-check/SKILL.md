---
name: winorbit-release-check
description: Walk WinOrbit's release gates (tests, smoke test, benchmark, installer, docs, notes) and prepare a release for the owner's approval, without publishing anything. Use when the owner talks about releasing, a new version, a beta, bumping VERSION, or "ship it".
disable-model-invocation: true
---

# Prepare a WinOrbit release (never publish it)

Releasing = changing `VERSION` + a "New in x.y" section in `.github/release-notes.md` + a push to `main`. GitHub Actions then builds and **publishes publicly**. So nothing in this skill pushes, tags or publishes. The owner gives that OK explicitly, every time.

1. **State check.**
   * Working tree clean? Every change committed in sensible commits?
   * Which branch are you on? What is in this release since the last tag (`git log <last-tag>..HEAD --oneline`)?
2. **Gates** (from `docs/PLAYBOOK.md` › Release gates). Run each one and record its result:
   * `dotnet build WinOrbit.sln` and `dotnet test tests\WinOrbit.Tests`: all green.
   * `.\tools\build-release.ps1`: the build succeeds. Note the artifact sizes.
   * **Smoke test** on the built app:
     * start;
     * the island on each edge;
     * media;
     * Control Centre;
     * light and dark;
     * open every settings page;
     * quit.

     Use the `winorbit-ui-check` skill's safety rules (back up and restore the owner's data).
   * **Idle benchmark** with the `winorbit-measure` skill: compare with the last release and the budgets.
   * **Installer:** install over the current version, check that settings survive, then check that uninstall is clean (ideally in a VM).
   * Releases that touch parsing, the pipe, the network, capture or the clipboard: run `/security-review`.
3. **Docs.**
   * README facts still true: test count, memory numbers (private bytes), privacy wording, the update-check wording.
   * USER-GUIDE and PRIVACY are up to date.
   * Release notes list what's new, **what was tested on what**, and known limits.
   * Experimental features are marked and off by default.
   * Never claim the build is signed unless it really is.
4. **Version.** Suggest the version number:
   * a beta (pre-release) for minor versions with new features;
   * a stable release after 7 quiet days.
5. **Hand over.** Summarise:
   * the gates passed and failed;
   * what was not tested;
   * the exact commands that would publish.

   Then **ask the owner** whether to push. Do nothing public until they say yes in this conversation.
