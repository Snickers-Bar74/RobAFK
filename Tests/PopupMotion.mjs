// Pass the path to a directory with Playwright installed. Chrome runs offline
// with a fake WebView host. No Windows game input is sent.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { resolve } from 'node:path';

const { chromium } = createRequire(resolve(process.argv[2] || '.', 'package.json'))('playwright');
const asset = (name, encoding = 'utf8') => readFileSync(new URL('../App/' + name, import.meta.url), encoding);
const styles = asset('Visuals.css') + asset('NetWorth.css') + asset('StackPrices.css') + asset('Keys.css') +
  asset('Winter.css').replace('/*SCENE*/', asset('Winter.jpg', 'base64'))
    .replace('/*CAP*/', asset('Snowcap.svg', 'base64')) +
  asset('Blackout.css').replace('/*ARCHIVO*/', asset('Archivo.woff2', 'base64'));
const script = asset('Popup.js')
  .replace('/*WORTH_JS*/', () => asset('NetWorth.js') + asset('StackPrices.js') + asset('Keys.js'))
  .replace('/*VISUALS_JS*/', () => asset('Visuals.js'))
  .replace('/*WINTER_JS*/', () => asset('Winter.js'))
  .replace('/*SNOW_JS*/', () => asset('Snow.js'))
  .replace('/*MOTION_JS*/', () => asset('Motion.js'));
const html = asset('Popup.html').replace('/*VISUALS_CSS*/', () => styles)
  .replace('/*APP_JS*/', () => script);
const browser = await chromium.launch({
  channel: 'chrome', headless: true, args: ['--disable-gpu', '--mute-audio'],
});
try {
  for (const reducedMotion of ['no-preference', 'reduce']) {
    const page = await browser.newPage({ reducedMotion, offline: true, viewport: { width: 420, height: 690 } });
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.evaluate(() => {
      window.chrome.webview = {
        postMessage() {},
        addEventListener(_, listener) { window.hostMessage = data => listener({ data }); },
      };
    });
    await page.setContent(html);
    assert.deepEqual(errors, []);
    const phases = await page.evaluate(() => {
      hostMessage({ type: 'init', refs: [], selected: 'one',
        library: { theme: 'winter', winter: true, snowfall: true, routes: [], keys: [5, 6, 7, 8, 9] },
        rooms: [{ id: 'one', name: 'Six tables', tables: 6, collected: 0, settings: { limit: 1 } }],
        prices: { enabled: false, items: [], overlay: { solo: true } },
        worth: { enabled: true, points: [] } });
      hostMessage({ type: 'visibility', visible: false });
      const layers = document.querySelector('.flurry').getAnimations({ subtree: true });
      layers.forEach((layer, i) => { layer.currentTime = 1234 + i * 500; });
      render();
      return document.querySelector('.flurry').getAnimations({ subtree: true })
        .map(layer => [Math.round(layer.currentTime), layer.playState]);
    });
    assert.deepEqual(phases, reducedMotion === 'reduce' ? [] : [[1234, 'paused'], [1734, 'paused']]);
    const result = await page.evaluate(() => {
      hostMessage({ type: 'visibility', visible: true });
      hostMessage({ type: 'started', kind: 'pilot', section: 0 });
      const step = (collected, active, fill) => hostMessage({
        type: 'status', section: 0,
        status: { phase: 'running', seconds: 4, detail: 'Harvest', completed: 0,
          pilot: { tables: 6, growing: 0, collected, active, fill } },
      });
      step(1, 2, 30);
      const meter = document.querySelector('progress');
      step(1, 2, 90);
      const preserved = meter === document.querySelector('progress') && meter.value === 90;
      step(3, 3, 0);
      const tiles = [...document.querySelectorAll('.progressStops span')];
      const marked = tiles.map(tile => tile.classList.contains('justCollected'));
      const motion = getComputedStyle(tiles[1].querySelector('svg')).animationName;
      step(3, 3, 10);
      return { preserved, marked, motion, repeated: !!document.querySelector('.justCollected') };
    });
    assert.deepEqual(result, { preserved: true, marked: [false, true, false, false, false, false],
      motion: reducedMotion === 'reduce' ? 'none' : 'harvest-check', repeated: false });
    await page.evaluate(() => go('worthEntry'));
    await page.fill('#bagValue', '1,000');
    await page.fill('#storageValue', '501');
    await page.fill('#excludedValue', '500');
    const preview = page.locator('#soloPreview');
    assert.equal(await preview.textContent(), 'Solo $1,502 · +$501 bonus');
    await page.evaluate(() => hostMessage({ type: 'worth', worth: { enabled: true, points: [] } }));
    assert.equal(await page.inputValue('#excludedValue'), '500');
    await page.fill('#excludedValue', '1501');
    assert.equal(await preview.textContent(), 'Solo $0 · $0 bonus');
    await page.fill('#excludedValue', '1502');
    assert.match(await preview.textContent(), /exceeds/);
    await page.fill('#excludedValue', '');
    assert.equal(await preview.textContent(), 'Solo estimate —');
    await page.fill('#excludedValue', '0');
    assert.equal(await preview.textContent(), 'Solo $2,252 · +$751 bonus');
    await page.evaluate(() => {
      const point = { manual: true, values: { bag: 1000, nightstand: 501, total: 1501 },
        at: new Date().toISOString(), soloPayout: 2252, eligible: 1501 };
      hostMessage({ type: 'worth', manualSaved: true, worth: { enabled: true, points: [point] } });
    });
    assert.equal(await page.locator('.soloPayout').textContent(), '$2,252');
    await page.click('[data-act="worth:history"]');
    assert.equal(await page.locator('.worthBonus').textContent(), 'Solo $2,252 · +$751 bonus');
    const keys = await page.evaluate(() => {
      const pixel = 'data:image/gif;base64,R0lGODlhAQABAAAAACw=';
      const keyRooms = [
        { key: 'a', name: 'Bank', place: 'Vault', low: 650000, high: 1020000, drills: 1, tool: 'drill', label: 'Whole bank' },
        { key: 'b', name: 'Pharmacies', place: 'Office', low: 30000, high: 30000, drills: 1, tool: 'mini_drill', label: 'Always spawns' },
        { key: 'c', name: 'Armory', place: 'Police', low: null, high: null, drills: 0, tool: 'mini_drill', label: 'Always spawns' }];
      const held = [{ key: 'b', count: 1 }];
      keysUI.set({ keyRooms, keyArt: { a: pixel, b: pixel, c: pixel }, bagKeys: { held: [], scanning: false } });
      go('pilot');
      const empty = document.querySelector('.keyStrip small').textContent;
      act('keys');
      const marks = () => [...document.querySelectorAll('#app .keyTile')].map(t => +!!t.querySelector('.keyHeld'));
      const before = marks();
      const scan = on => hostMessage({ type: 'bagKeys', bagKeys: { held: [], scanning: on } });
      scan(true); act('keys:scan'); scan(false);
      const cancelled = document.querySelector('.notice')?.textContent || '';
      scan(true); scan(false);
      const none = document.querySelector('.notice')?.textContent || '';
      hostMessage({ type: 'bagKeys', bagKeys: { held, scanning: false } });
      const prices = [...document.querySelectorAll('#app .keyTile b')].map(b => b.textContent);
      const tile = document.querySelector('#app [data-act="keys:pick:b"]');
      tile.focus();
      act('keys:pick:b');
      const motion = getComputedStyle(document.querySelector('#app .keyHead')).animationName;
      return { empty, cancelled, none: none.includes('No room keys'), before, after: marks(), prices, motion, name: document.querySelector('#app .keyHead h2').textContent,
        kept: document.activeElement === tile && tile.getAttribute('aria-pressed') === 'true' };
    });
    assert.deepEqual(keys, { empty: 'What each one opens', cancelled: '', none: true, before: [0, 0, 0], after: [0, 1, 0], prices: ['$650k+', '$30k+', 'Random'],
      motion: reducedMotion === 'reduce' ? 'none' : 'key-swap-b', name: 'Pharmacies', kept: true });
    assert.deepEqual(errors, []);
    await page.close();
    console.log('PASS snow, live meter, table feedback, manual loot, history and keys:', reducedMotion);
  }
} finally {
  await browser.close();
}
