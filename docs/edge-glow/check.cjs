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
          cancelAnimationFrame(frame);
          paint(.52);
          const edge = document.querySelector('.edge');
          return [Number(getComputedStyle(edge).opacity),
            [...edge.children].every(el => getComputedStyle(el).maskImage !== 'none'),
            document.documentElement.scrollWidth];
        });
        assert.ok(data[0] > .79 && data[0] < .80);
        assert.ok(data[1]);
        assert.equal(data[2], width);
        assert.equal(await choices.nth(i).getAttribute('aria-pressed'), 'true');
        if (out && i === 0) await page.screenshot({ path: path.join(out, 'glow-' + width + '.png'), fullPage: true });
      }
      for (const origin of [2, 0, 1, 3]) {
        await page.selectOption('#origin', String(origin));
        const values = await page.evaluate(origin => {
          cancelAnimationFrame(frame);
          const alpha = side => {
            const canvas = edge.children[side % 4];
            return canvas.getContext('2d').getImageData(canvas.width >> 1, canvas.height >> 1, 1, 1).data[3];
          };
          paint(.14);
          const start = [alpha(origin), alpha(origin + 1), alpha(origin + 2)];
          paint(.57);
          const travel = [alpha(origin + 1), alpha(origin + 2)];
          paint(.84);
          const meeting = alpha(origin + 2);
          const depth = t => {
            paint(t);
            const m = new DOMMatrix(getComputedStyle(edge.children[origin]).transform);
            return Math.min(m.a, m.d);
          };
          return [...start, ...travel, meeting, depth(.95), depth(1.19), depth(1.87)];
        }, origin);
        const [near, side, far, during, before, after, swell, recoil, rest] = values;
        assert.ok(near > 100 && side === 0 && far === 0);
        assert.ok(during > 100 && before === 0 && after > 170);
        assert.ok(swell > .94 && recoil < .50 && rest > .59 && rest < .65);
      }
      await page.check('#slow');
      await page.waitForFunction(() => Number(getComputedStyle(edge).opacity) > .7);
      assert.ok(await page.evaluate(() => frame > 0));
      await choices.nth(8).focus();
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
      assert.equal(await page.evaluate(() => frame), 0);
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
