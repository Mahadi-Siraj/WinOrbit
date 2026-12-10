---
paths:
  - "src/WinOrbit/Island/**"
  - "src/WinOrbit/Design/**"
  - "src/WinOrbit/Widgets/**"
  - "src/WinOrbit/Shell/**"
  - "**/*.xaml"
---

# Island and UI work

The colours, sizes, lettering and motion numbers to use are in `docs/DESIGN-SYSTEM.md`. Read it before adding UI.

* **Every island change must work in all variants:**
  * all four screen edges (top, bottom, left, right);
  * every island shape;
  * Reduced Motion on;
  * light and dark themes.

  Think through each case before calling it finished.
* **Use the design system, not one-off values.** Take colours, radii, spacing, type and durations from the existing tokens and `WidgetLook`. Never hard-code a colour; theme colours must keep at least 4.5:1 text contrast.
* **Respect the motion budgets:** stop work when the island is hidden, in a game or off-screen. Use no per-frame allocations. Use springs from `Design/Springs.cs`.
* **Accessibility:**
  * new clickable things need `AutomationProperties.Name` and keyboard focus;
  * status needs more than colour (an icon or text);
  * visualisers never flash more than 3 times a second.
* **Look before you finish:** run the `winorbit-ui-check` skill (screenshots of the real app, dark and light, the affected edges) before calling a visual change done. The owner's bar is "unique, stylish, never generic".
