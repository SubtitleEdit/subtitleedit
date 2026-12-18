const assert = require('node:assert/strict');
const { chromium } = require('playwright-core');
const { execFileSync } = require('node:child_process');
const { mkdtempSync, readFileSync, rmSync } = require('node:fs');
const { join } = require('node:path');
const { tmpdir } = require('node:os');

async function run(browser, dir) {
    const url = new URL(process.argv[2] || 'http://127.0.0.1:5188/');
    const context = await browser.newContext({ hasTouch: true, viewport: { width: 820, height: 1080 } });
    const first = await context.newPage();
    await first.goto(url.href);
    await first.waitForSelector('#open:enabled');
    await first.waitForFunction(() => document.querySelector('#offlineStatus').textContent.startsWith('Ready offline'));
    await first.evaluate(async () => { await navigator.serviceWorker.ready; });
    // Simulate storage eviction and make sure readiness is checked against the actual files.
    await first.evaluate(async () => {
        const name = (await caches.keys()).find(key => key.startsWith('subtitle-edit:'));
        const cache = await caches.open(name);
        if (!await cache.delete('./NotoSansCJKtc-Regular.otf')) throw new Error('Missing offline font');
    });
    await context.setOffline(true);
    await first.click('#fileActions');
    await first.click('#offlineAccess');
    await first.waitForSelector('#prepareOffline:visible');
    await context.setOffline(false);
    await first.waitForFunction(() => document.querySelector('#offlineStatus').textContent.startsWith('Ready offline'));
    await first.close();

    await context.setOffline(true);
    const page = await context.newPage();
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));
    page.on('requestfailed', r => console.log(r.url().slice(0, 130), r.failure().errorText));
    const response = await page.goto(new URL('./?offline-test', url).href);
    assert(response.fromServiceWorker());
    await page.waitForSelector('#open:enabled');
    await page.click('#fileActions');
    await page.click('#offlineAccess');
    await page.waitForFunction(() => document.querySelector('#offlineStatus').textContent.startsWith('Ready offline'));
    await page.click('#offline form button:first-child');

    const clip = join(dir, 'sample.mp4');
    execFileSync('ffmpeg', ['-loglevel', 'error', '-f', 'lavfi', '-i', 'color=s=320x180:r=10',
        '-f', 'lavfi', '-i', 'anullsrc=r=48000:cl=mono', '-t', '5', '-c:v', 'libx264', '-c:a', 'aac', clip]);
    await page.setInputFiles('#file', clip);
    await page.waitForFunction(() => document.querySelector('#status').textContent.includes('ready'));
    const font = page.waitForResponse('**/NotoSansCJKtc-Regular.otf');
    await page.setInputFiles('#subs', { name: 'local.srt', mimeType: 'text/plain',
        buffer: Buffer.from('1\n00:00:00,500 --> 00:00:03,000\n繁體中文\n') });
    assert((await font).fromServiceWorker());
    await page.waitForFunction(() => document.querySelector('#text').value === '繁體中文');
    await page.fill('#text', '繁體中文 edited');
    await page.press('#text', 'Tab');
    const download = page.waitForEvent('download');
    await page.click('#save');
    assert.match(readFileSync(await (await download).path(), 'utf8'), /繁體中文 edited/);
    assert.deepEqual(errors, []);
    console.log('Offline launch, waveform, Chinese import, edit and SRT export passed');
}

(async () => {
    const dir = mkdtempSync(join(tmpdir(), 'se-offline-'));
    const browser = await chromium.launch({ channel: 'chrome', args: ['--enable-unsafe-swiftshader'] });
    try { await run(browser, dir); }
    finally { await browser.close(); rmSync(dir, { recursive: true, force: true }); }
})().catch(error => { console.error(error); process.exitCode = 1; });
