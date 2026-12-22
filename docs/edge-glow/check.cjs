// Run with Node, Playwright and Chromium. An optional output directory gets preview images.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const html = fs.readFileSync(path.join(__dirname, 'index.html'), 'utf8');
const out = process.argv[2];

async function check() {
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH || undefined });
  const errors = [];
  try {
    for (const width of [320, 390, 768, 1024, 1360]) {
      const page = await browser.newPage({ viewport: { width, height: 880 }, offline: true, reducedMotion: 'no-preference' });
      page.on('request', r => errors.push(r.url()));
      page.on('pageerror', e => errors.push(e.message));
      page.on('console', m => { if (m.type() === 'error') errors.push(m.text()); });
      await page.setContent(html);
      const choices = page.locator('#choices button');
      assert.equal(await choices.count(), 9);
      for (let i = 0; i < 9; i++) {
        await choices.nth(i).click();
        const data = await page.evaluate(() => {
          const animations = document.getAnimations();
          for (const a of animations) { a.pause(); a.currentTime = 320; }
          const edge = document.querySelector('.edge');
          return [animations.length, Number(getComputedStyle(edge).opacity),
            [...edge.children].every(el => getComputedStyle(el).backgroundImage.includes('gradient') && getComputedStyle(el).maskImage !== 'none'),
            document.documentElement.scrollWidth];
        });
        assert.equal(data[0], 5);
        assert.ok(data[1] > .54 && data[1] <= .551);
        assert.ok(data[2]);
        assert.equal(data[3], width);
        assert.equal(await choices.nth(i).getAttribute('aria-pressed'), 'true');
        if (out && i === 0) await page.screenshot({ path: path.join(out, 'glow-' + width + '.png'), fullPage: true });
      }
      await page.keyboard.press('ArrowRight');
      assert.equal(await page.innerText('#scene'), 'Charging');
      await page.click('#expand');
      assert.equal(await page.evaluate(() => document.activeElement.id), 'exit');
      await page.keyboard.press('ArrowRight');
      assert.equal(await page.innerText('#scene'), 'Full charge');
      await page.click('#prev');
      assert.equal(await page.innerText('#scene'), 'Charging');
      await page.click('#again');
      assert.equal(await page.innerText('#scene'), 'Charging');
      await page.keyboard.press('Escape');
      assert.equal(await page.evaluate(() => document.activeElement.id), 'expand');
      await page.fill('#words', '  Hello   <b>Moon</b>  🌙  ');
      await page.press('#words', 'Enter');
      await page.click('#replay');
      assert.equal(await page.innerText('#message'), 'Hello <b>Moon</b> 🌙');
      assert.equal(await page.locator('#message *').count(), 0);
      assert.equal(await page.evaluate(() => document.querySelector('.edge').getAnimations({ subtree: true }).length), 0);
      await page.emulateMedia({ reducedMotion: 'reduce' });
      await page.waitForFunction(() => document.querySelector('#reduce').checked);
      await page.press('#intensity', 'End');
      assert.equal(await page.innerText('#amount'), '100%');
      assert.equal(await page.evaluate(() => document.getAnimations().length), 1);
      assert.equal(await page.evaluate(() => getComputedStyle(document.querySelector('.edge')).opacity), '0.65');
      await page.evaluate(() => document.getAnimations().forEach(a => a.finish()));
      assert.equal(await page.evaluate(() => getComputedStyle(document.querySelector('.edge')).opacity), '0');
      await page.close();
      console.log(width + 'px passed');
    }
    assert.deepEqual(errors, []);
  } finally {
    await browser.close();
  }
}
check().catch(e => { console.error(e); process.exitCode = 1; });
