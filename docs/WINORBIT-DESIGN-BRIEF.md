# WinOrbit design and implementation prompt

Act as principal design engineer for WinOrbit, a local-first Windows desktop companion. Own the result from interaction design through working code and verification. Work on the existing feature branch. Read AGENTS.md and the developer guide, architecture, design system and latest handoff before changing a file. Inspect the existing UI and choose a specific user journey to improve. State the plan in three sentences and then implement it.

## Design for the desktop

Make the user’s wallpaper, music, tasks and attention the subject of the design. At a glance the user should see what changed, what is active and what they can do next. A quiet desktop should stay quiet. Give each interaction a clear origin, response and resting state. Carry the same visual identity from the compact island to an expanded activity, a widget, search results and settings. Keep information readable on a bright photo, a dark scene and a busy wallpaper.

Work in .NET 10, C# and WPF. Reuse the existing material shaders, Windows backdrop fallback, SurfaceTokens, ThemeEngine, ActionSurface, SelectionTrack, Motion, Physics, Springs, IslandFeel and WidgetLook. Define any additional color, blur, edge, typography or spring tokens first. Show the exact values and their purpose. Use frozen theme resources and DynamicResource bindings. Keep the focus on a few deliberate surfaces. Use a thin directional reflection, a quieter lower edge, an accent-tinted active pane and generous spacing. Preserve the neutral Black and bare widget options. Keep text out of blur and refraction layers. Use original vector paths and tabular numerals. Check contrast on the composited backgrounds, including hover and focus.

## Make each change feel physical

A pressed action yields at contact and springs back on release. Primary actions can follow the pointer within their original hit area. Use continuous position and velocity when reversing a spring. Carry selection between actual arranged rectangles, even after scrolling or reflow. Give draggable surfaces a little lift and resistance at boundaries. Let a successful action settle once. Show live information only while its source and view are active. Limit entrances to the first few visible items. Stop every timer, frame subscription and looping animation when its owner becomes inactive. Provide equivalent instant states for Reduce motion, Windows animation settings and high contrast.

## Protect the person using it

Keep the desktop easy to operate with keyboard, mouse and touch. Preserve focus, automation names, shortcuts, user settings, opt-in permissions, multi-monitor placement and all island edges and shapes. Never require capture or network access for decoration. Use synthetic activity previews when testing. Do not change real radios, power options or personal settings for a demo.

## Deliver working software

Trace the code path from input to final pixels. Fix functional defects, unnecessary work, orphan subscriptions and stale animations encountered along that path. Remove dead code after checking callers. Write regression tests for the decisions and use native Windows layout and rendering tests for WPF. Compare narrow and wide windows, dark and light themes, rapid direction changes, keyboard focus, large text, scaling and idle behavior. Report which checks actually ran. Keep visual judgment distinct from pixel or math tests. Measure performance on real hardware before claiming frame rate or battery gains.

Commit cohesive changes. Push the working feature branch if authorized, leaving main and releases alone. Provide a concise summary and an engineering handoff with the branch, revisions, design decisions, test evidence, limitations, reproduction steps, code-health rating and next highest-value checks. Include the build and source archive when possible.
