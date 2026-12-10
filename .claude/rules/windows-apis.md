---
paths:
  - "src/WinOrbit/Interop/**"
  - "src/WinOrbit/Services/**"
  - "src/WinOrbit/Capture/**"
  - "src/WinOrbit/Game/**"
---

# Windows API work

* **Check APIs in Microsoft's docs before using them.** For any Win32, WinRT, COM, DWM, Core Audio or WPF API you add or change, look it up with the `microsoft-docs` MCP tools (`microsoft_docs_search`, then `microsoft_docs_fetch` for the reference page). Confirm three things:
  * the exact signature;
  * the minimum Windows build;
  * whether it needs package identity or admin rights.

  Don't write a signature from memory.
* **Supported builds.** WinOrbit supports Windows 10 22H2 (build 19045) and Windows 11. When an API needs a newer build, check the version at runtime and fall back to something else (hide the feature or use a simpler path) rather than throwing.
* **Undocumented APIs need a safe fallback.** Examples are `IPolicyConfig` and the Night-light CloudStore blob. Every such use needs a safe fallback and a code comment saying it is undocumented. Never show wrong state when unsure; hide it instead.
* **Stay inside the rules.**
  * P/Invoke goes only in `Interop/Native.cs`, as `[LibraryImport]`.
  * Network access goes only through `Services/Network.cs`, behind an off-by-default switch, and listed in `docs/PRIVACY.md`.
* **Never log private content.** That means clipboard text, notification text, window titles of non-player apps, and API keys.
* **No polling where Windows sends notifications.** If you must poll, say why in a comment and stop when nobody is looking.
