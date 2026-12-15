// Loads the built game in headless Chrome and prints the console, to catch startup crashes in CI.
// Usage: node smoke.mjs <url> <seconds> [extra chrome args...]
import { chromium } from 'playwright-core';
const [url, secs = '75', ...extra] = process.argv.slice(2);
const browser = await chromium.launch({
  executablePath: '/usr/bin/google-chrome', headless: true,
  args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist', ...extra],
});
const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
page.on('console', m => console.log(`[console.${m.type()}] ${m.text()}`.slice(0, 4000)));
page.on('pageerror', e => console.log(`[pageerror] ${String(e.stack || e).slice(0, 6000)}`));
page.on('dialog', async d => { console.log(`[dialog] ${d.message().slice(0, 6000)}`); await d.dismiss(); });
await page.goto(url);
await page.waitForTimeout(Number(secs) * 1000);
await page.screenshot({ path: 'smoke.png' });
await browser.close();
