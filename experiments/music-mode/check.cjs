const { chromium } = require("playwright"),
  assert = require("node:assert/strict");
(async () => {
  const b = await chromium.launch({
    executablePath: process.env.CHROMIUM_PATH || undefined,
  });
  try {
    const p = await b.newPage({ viewport: { width: 1360, height: 850 } }),
      errors = [];
    p.on("pageerror", (e) => errors.push(e.message));
    p.on("request", (r) => {
      if (r.url().startsWith("http")) errors.push(r.url());
    });
    const html = require("./standalone.cjs")();
    await p.setContent(html);
    await p.waitForFunction(
      () => document.querySelector("audio").readyState > 1,
    );
    await p.focus("#options");
    await p.keyboard.press("Enter");
    await p.keyboard.press("Tab");
    assert(await p.locator("#motion").evaluate((el) => el === document.activeElement));
    await p.keyboard.press("Escape");
    assert(await p.isHidden("#settings"));
    await p.focus("#locale");
    await p.keyboard.press("Escape");
    assert(await p.locator("#locale").evaluate((el) => el === document.activeElement));
    await p.emulateMedia({ reducedMotion: "reduce" });
    await p.waitForFunction(() => $("motion").checked);
    await p.emulateMedia({ reducedMotion: "no-preference" });
    await p.waitForFunction(() => !$("motion").checked);
    // One hundred frames within the same bar and cue should leave the UI alone.
    assert.equal(await p.evaluate(() => {
      render(1);
      const observer = new MutationObserver(() => {});
      observer.observe(document.body, { attributes: true, childList: true, subtree: true });
      const ctx = $("wave").getContext("2d");
      let paints = 0;
      const clear = ctx.clearRect;
      ctx.clearRect = function (...args) { paints++; clear.apply(this, args); };
      for (let i = 0; i < 100; i++) render(1 + i / 10000);
      const changes = observer.takeRecords().length;
      observer.disconnect();
      ctx.clearRect = clear;
      render(0);
      return changes + paints;
    }), 0);
    await p.click("#stars");
    await p.click('button[data-t="12"]');

    const points = () => p.locator("#dots").innerHTML();
    let first = await points();
    assert(first.includes("hot"));
    await p.click('button[data-t="36"]');
    assert.equal(await points(), first);
    await p.click("#prev");
    assert.equal(await p.innerText("#now"), "We return");
    await p.click('button[data-t="24"]');
    assert(!(await p.isVisible("#dots")));
    await p.click("#line");
    await p.click("#play");
    await p.waitForTimeout(600);
    const t = () =>
      p.evaluate(() => document.querySelector("audio").currentTime);
    assert((await t()) > 24.2);
    let prior = await t();
    await p.click("#stars");
    await p.click("#play");
    assert((await t()) >= prior && (await t()) < prior + 1);
    await p.click("#options");
    await p.check("#motion");
    await p.uncheck("#timing");
    assert(await p.isVisible("#transcript"));
    assert(!(await p.isVisible("#dots")));
    await p.click('button[data-t="36"]');
    assert.equal(await p.getAttribute('button[data-t="36"]', "aria-current"), "true");
    await p.selectOption("#locale", "ar");
    assert.equal(await p.getAttribute("#transcript", "dir"), "rtl");
    await p.selectOption("#locale", "en");
    await p.click("#options");
    await p.check("#timing");
    await p.click("#options");
    await p.click("#loop");
    await p.evaluate(() => jump(11.9));
    await p.click("#play");
    await p.waitForTimeout(400);
    await p.click("#play");
    assert((await t()) < 1);
    await p.click("#loop");
    for (const [w, h] of [
      [1360, 850],
      [1280, 720],
      [1024, 720],
      [768, 768],
      [390, 810],
      [320, 720],
    ]) {
      await p.setViewportSize({ width: w, height: h });
      for (const lang of ["en", "ar", "bn"]) {
        await p.selectOption("#locale", lang);
        let failures = await p.evaluate(() =>
          cues
            .map((v, i) => {
              render(v);
              let l = $("lines").getBoundingClientRect(),
                a = $("before").getBoundingClientRect(),
                b = $("now").getBoundingClientRect(),
                c = $("after").getBoundingClientRect();
              return [
                i,
                document.documentElement.scrollWidth > innerWidth,
                a.bottom > b.top || b.bottom > c.top || c.bottom > l.bottom + 1,
              ];
            })
            .filter((r) => r[1] || r[2]),
        );
        assert.deepEqual(
          failures,
          [],
          "Text overlap at " + w + "px in " + lang,
        );
      }
    }
    assert.deepEqual(errors, []);
    console.log(
      "playback, cue jumps, repeat geometry, section loop, mode switches, timing fallback and offline checks passed",
    );
  } finally {
    await b.close();
  }
})();
