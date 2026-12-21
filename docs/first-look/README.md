# WinOrbit screenshot tour

Open [index.html](index.html) from a local checkout. The screenshots come from the existing product gallery. This tour demonstrates five island views. The screenshots are static, so use the arrows, keyboard or named buttons to explore them. Only the public release link leaves the page.

To export one HTML file with the six images embedded, run these commands from the repository root. Choose a new filename each time. Export needs only Node.js. The optional offline check needs Playwright and Chromium. Set `CHROMIUM_PATH` for a system browser.

```sh
node docs/first-look/export.cjs ../WinOrbit-First-Look.html
node docs/first-look/check.cjs ../WinOrbit-First-Look.html
```

The check covers each view at five viewport sizes, navigation in both directions, keyboard wrapping, image loading, horizontal overflow and HTTP requests. It loads the exported HTML in an offline browser context. It does not exercise the Windows application.
