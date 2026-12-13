const assert = require('node:assert/strict');
const { execFileSync } = require('node:child_process');
const { mkdtempSync, rmSync } = require('node:fs');
const { tmpdir } = require('node:os');
const { join } = require('node:path');
const { chromium } = require('playwright-core');

async function run(page, directory) {
    const clip = join(directory, 'variable.mp4');
    execFileSync('ffmpeg', ['-loglevel', 'error', '-f', 'lavfi', '-i', 'testsrc2=s=320x180:r=10:d=6',
        '-vf', "select='not(eq(n,2))'", '-vsync', 'vfr', '-c:v', 'libx264', '-g', '10', clip]);
    const errors = [];
    page.on('pageerror', e => { errors.push(e.message); console.error(e.message.slice(0, 200)); });
    const wait = (selector, value) => page.waitForFunction(([selector, value]) =>
        document.querySelector(selector).textContent.includes(value), [selector, value]);
    await page.goto(process.argv[2] || 'http://127.0.0.1:5188/');
    await page.waitForSelector('#open:enabled');
    page.setDefaultTimeout(7500);
    await page.setInputFiles('#file', clip);
    await page.waitForSelector('#frameNext:enabled');
    await wait('#frameNumber', '59');
    const menu = async (popup, id) => { await page.click('#' + popup); await page.click('#' + id); };
    const cue = id => menu('cueActions', id);
    const tool = id => menu('tools', id);
    const file = id => menu('fileActions', id);
    async function checkTime(target) {
        await page.waitForFunction(t => {
            const v = document.querySelector('video');
            return v.paused && !v.seeking && Math.abs(v.currentTime - t) < .001;
        }, target, { timeout: 5000 });
    }
    await page.click('#frameNext');
    await checkTime(.1);
    await page.keyboard.press('Period');
    await checkTime(.3);
    await page.click('#frameBack');
    await checkTime(.1);
    await page.keyboard.press('Comma');
    await checkTime(0);
    await file('keyNext');
    await checkTime(1.1);
    await file('keyBack');
    await checkTime(0);
    await file('gotoPosition');
    await page.fill('#positionFrame', '3');
    await page.click('#positionForm .primary');
    await checkTime(.3);
    console.log('Variable frame timestamps and keyframe seeking passed');
    await page.setInputFiles('#subs', { name: 'sample.srt', mimeType: 'text/plain', buffer: Buffer.from(`1
00:00:01,000 --> 00:00:01,900
<i>We are</i>

2
00:00:02,100 --> 00:00:03,000
going home…

3
00:00:04,000 --> 00:00:05,000
Hello

4
00:00:04,000 --> 00:00:05,000
Goodbye
`) });
    await wait('#subname', '4 cues');
    await cue('frameLater');
    assert.equal(await page.inputValue('#showTime'), '00:00:01.100');
    await page.click('#undo');
    await cue('insertBefore');
    await wait('#subname', '5 cues');
    assert.equal(await page.inputValue('#duration'), '0.976');
    await page.click('#undo');
    await cue('bookmark');
    await page.click('#next');
    await cue('previousMark');
    await wait('#current', '#1 ');
    await file('browse');
    await page.check('#onlyBookmarks');
    assert.equal(await page.locator('#foundList button').count(), 1);
    await page.click('#foundList button');
    for (const [id, expected] of [['shortLines', 'going home'], ['continuations', 'going home'],
        ['sameTime', 'Hello\nGoodbye'], ['formatting', '<b>We are</b>'], ['unicode', 'going home']]) {
        await tool(id);
        const after = await page.locator('#changes ins').allTextContents();
        assert(after[0]?.includes(expected), id + ' ' + JSON.stringify(after) + ' ' + await page.innerText('#summary'));
        if (id === 'unicode') assert(!after[0].includes('…'));
        await page.click('#applyBatch');
        if (['shortLines', 'continuations', 'sameTime'].includes(id)) {
            const count = await page.locator('video').evaluate(v => v.textTracks[0].cues.length);
            assert(count < 4, id);
        }
        await page.click('#undo');
        await wait('#subname', '4 cues');
    }
    await file('swapPanes');
    assert(await page.locator('#workspace').evaluate(e => e.classList.contains('swapped')));
    assert.deepEqual(errors, []);
    console.log('Bookmarks, editing commands and five desktop tools passed');
}

(async () => {
    const browser = await chromium.launch({ channel: 'chrome', args: ['--enable-unsafe-swiftshader'] });
    const directory = mkdtempSync(join(tmpdir(), 'se-frame-test-'));
    try {
        await run(await browser.newPage({ viewport: { width: 1024, height: 768 }, hasTouch: true }), directory);
    } finally {
        await browser.close();
        rmSync(directory, { recursive: true, force: true });
    }
})().catch(error => { console.error(error); process.exitCode = 1; });
