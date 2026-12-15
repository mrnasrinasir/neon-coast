// Loads the built game in headless Chrome and prints the console, to catch startup crashes in CI.
// Usage: node smoke.mjs <url> <seconds> <mode: desktop|phone> [extra chrome args...]
import { chromium, devices } from 'playwright-core';
const [url, secs = '75', mode = 'desktop', ...extra] = process.argv.slice(2);
const browser = await chromium.launch({
  executablePath: '/usr/bin/google-chrome', headless: true,
  args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist', ...extra],
});
const ctx = mode === 'phone'
  ? await browser.newContext({ ...devices['iPhone 13'], deviceScaleFactor: 1 })
  : await browser.newContext({ viewport: { width: 1280, height: 720 } });
const page = await ctx.newPage();
const seen = new Map();
page.on('console', m => {
  const t = `[console.${m.type()}] ${m.text()}`.slice(0, 4000);
  const k = t.slice(0, 120); const n = (seen.get(k) || 0) + 1; seen.set(k, n);
  if (n <= 2) console.log(t); else if (n === 3) console.log(`  (repeats of: ${k})`);
});
page.on('pageerror', e => console.log(`[pageerror] ${String(e.stack || e).slice(0, 8000)}`));
page.on('dialog', async d => { console.log(`[dialog] ${d.message().slice(0, 8000)}`); await d.dismiss(); });
await page.goto(url);
const end = Date.now() + Number(secs) * 1000;
let taps = 0;
while (Date.now() < end) {
  await page.waitForTimeout(3000);
  if (mode === 'phone' && taps < 15) {
    try { await page.touchscreen.tap(195 + (taps % 3) * 40, 600); taps++; } catch (e) { console.log('tap failed ' + e); }
  }
}
await page.screenshot({ path: `smoke-${mode}.png` });
await browser.close();
