const assert = require('node:assert/strict');
const { createHash } = require('node:crypto');
const { readFileSync } = require('node:fs');
const { createServer } = require('node:http');
const { join } = require('node:path');
const { chromium } = require('playwright-core');

// Keep a tab on v1 while v2 waits. Use the actual worker with a tiny asset list.
const worker = readFileSync(join(__dirname, '../offline-worker.js'), 'utf8');
const offline = readFileSync(join(__dirname, '../wwwroot/offline.js'), 'utf8');
const html = `<link rel="manifest" href="manifest.webmanifest">
    <button id="offlineAccess"></button><span id="offlineStatus"></span><button id="prepareOffline"></button>
    <script type="module">import { initOffline } from './offline.js'; initOffline();</script>`;
const hash = 'sha256-' + createHash('sha256').update(html).digest('base64');
let version = 1;
let available = true;
const server = createServer((req, res) => {
    res.setHeader('Cache-Control', 'no-store');
    if (req.url === '/offline-worker.js' || req.url === '/offline.js') {
        res.setHeader('Content-Type', 'text/javascript');
        res.end(req.url === '/offline.js' ? offline :
            `const version = "${version}", assets = {"index.html":"${hash}"};\n` + worker);
    } else if (req.url === '/' || req.url === '/index.html') {
        res.setHeader('Content-Type', 'text/html');
        res.statusCode = available ? 200 : 503;
        res.end(html);
    } else {
        res.writeHead(404).end();
    }
});

async function run(page) {
    await page.goto('http://127.0.0.1:' + server.address().port);
    const status = page.locator('#offlineStatus');
    await status.filter({ hasText: 'Ready offline' }).waitFor();
    version++;
    await page.evaluate(async () => { await (await navigator.serviceWorker.ready).update(); });
    await page.waitForFunction(async () => !!(await navigator.serviceWorker.ready).waiting);

    available = false;
    await page.evaluate(async () => {
        for (const version of [1, 2]) {
            const cache = await caches.open('subtitle-edit:' + location.href + ':' + version);
            if (!await cache.delete('./index.html')) throw new Error('Missing fixture asset');
        }
        window.dispatchEvent(new Event('online'));
    });
    await status.filter({ hasNotText: 'Preparing' }).waitFor();
    assert.match(await status.textContent(), /Could not prepare/);

    available = true;
    await page.click('#prepareOffline');
    await status.filter({ hasText: 'Update downloaded' }).waitFor();
    for (const version of [1, 2]) {
        assert.ok(await page.evaluate(async v =>
            !!await caches.match('./index.html', { cacheName: 'subtitle-edit:' + location.href + ':' + v }), version));
    }
    // The host may have retired the old build. Reopening must still be offered
    // when the waiting build is complete and only the active cache is damaged.
    available = false;
    await page.evaluate(async () => {
        const cache = await caches.open('subtitle-edit:' + location.href + ':1');
        if (!await cache.delete('./index.html')) throw new Error('Missing active asset');
        window.dispatchEvent(new Event('online'));
    });
    await status.filter({ hasNotText: 'Preparing' }).waitFor();
    assert.match(await status.textContent(), /Close all editor windows and reopen/);
    assert.match(await status.textContent(), /current version/i);
    console.log('Pending update verifies both caches, repairs on retry and handles a retired build');
}

(async () => {
    const browser = await chromium.launch({ channel: 'chrome' });
    try {
        await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
        await run(await browser.newPage());
    } finally {
        server.close();
        await browser.close();
    }
})().catch(error => { console.error(error); process.exitCode = 1; });
