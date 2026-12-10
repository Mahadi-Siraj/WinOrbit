---
name: winorbit-measure
description: Measure WinOrbit's real cost (idle CPU, private bytes and working set, handles, network sockets, start-up) and compare with a baseline. Use for any performance claim, before/after a change that touches timers, rendering, live glass, media or memory, or when updating README/TEST-REPORT numbers.
---

# Measure WinOrbit

Numbers only count if they are reproducible. Keep the raw JSON and say exactly how it was produced.

1. **Setup.** Write down:
   * which build (installed `%LOCALAPPDATA%\Programs\WinOrbit\WinOrbit.exe`, or a fresh `dotnet build -c Release` output);
   * the commit;
   * the settings in use (default or the owner's);
   * that the PC was otherwise idle.

   Measure **one** copy of WinOrbit only.
2. **Start.** Launch with `--startup` (no main window). Wait 60 s for start-up work to settle before sampling.
3. **Idle sample.** Run `.\tools\bench.ps1 -Seconds 300 -Out <scratchpad>\bench-<label>.json`. Report:
   * average CPU % of one core and of the machine;
   * **private bytes** min and max, plus working set average and max (always quote private bytes, not only working set);
   * handles first → last (growth = possible leak).
4. **Network.** Run `Get-NetTCPConnection -OwningProcess (Get-Process WinOrbit).Id` and `Get-NetUDPEndpoint -OwningProcess …`. With default settings the expected count is **0 and 0**. Anything else is a finding.
5. **Active states** (when relevant): repeat the sample with media playing, with live glass on and with the Control Centre open. Label each run.
6. **Memory detail** (optional): `WinOrbit.exe --memory-report` writes a breakdown to the local log.
7. **Frame timing** (only if PresentMon is installed): run `PresentMon` console against `WinOrbit.exe` while the island animates. Report the share of frames on time and the worst frame.
8. **Compare** with the previous JSON, if one exists, and with the budgets in `docs/research/04-engineering.md` §43. Call out any regression over 10 %.

**Rules.**

* Don't change the owner's settings for a measurement unless you back up first with `tools\user-data.ps1`.
* Don't toggle Wi-Fi, Bluetooth, dark mode or night light.
* Report what wasn't measured (GPU time, laptop battery, other hardware).
