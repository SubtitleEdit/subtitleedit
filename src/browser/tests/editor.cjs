const assert = require('node:assert/strict');
const { execFileSync } = require('node:child_process');
const { mkdtempSync, readFileSync, rmSync } = require('node:fs');
const { tmpdir } = require('node:os');
const { join } = require('node:path');
const { chromium } = require('playwright-core');

async function run(page, directory) {
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    const clip = join(directory, 'silent.mp4');
    execFileSync('ffmpeg', ['-loglevel', 'error', '-f', 'lavfi', '-i', 'color=s=320x180:r=10',
        '-f', 'lavfi', '-i', 'anullsrc=r=48000:cl=mono', '-t', '10', '-c:v', 'libx264', '-c:a', 'aac', clip]);
    const ready = () => page.waitForSelector('#open:enabled');
    const tool = async id => { await page.click('#tools'); await page.click('#' + id); };
    const waitForText = (selector, value) => page.waitForFunction(([selector, value]) =>
        document.querySelector(selector).textContent.includes(value), [selector, value]);
    await page.goto(process.argv[2] || 'http://127.0.0.1:5188/');
    await ready();
    await page.setInputFiles('#file', clip);
    await waitForText('#status', 'ready');
    const box = await page.locator('#timeline').boundingBox();
    async function drag(from, to) {
        const y = box.y + box.height / 2;
        await page.mouse.move(box.x + from * box.width, y);
        await page.mouse.down();
        await page.mouse.move(box.x + to * box.width, y, { steps: 8 });
        await page.mouse.up();
    }
    // Draw the first cue with no subtitle file and verify that typing replaces the placeholder.
    await drag(.10, .25);
    await waitForText('#subname', '1 cue');
    assert.equal(await page.inputValue('#showTime'), '00:00:01.000');
    assert.equal(await page.inputValue('#duration'), '1.500');
    await page.keyboard.type('First cue');
    assert.equal(await page.inputValue('#text'), 'First cue');
    await page.locator('#text').blur();
    await page.click('#undo');
    await page.click('#undo');
    assert(await page.isDisabled('#save'));

    // A long cue can overlap the next one, but resizing must keep draft rows in start order.
    await page.setInputFiles('#subs', {
        name: 'overlap.srt', mimeType: 'text/plain',
        buffer: Buffer.from('1\n00:00:01,000 --> 00:00:09,000\nLong\n\n2\n00:00:03,000 --> 00:00:04,000\nShort\n')
    });
    await waitForText('#subname', 'overlap.srt');
    await page.locator('video').evaluate(video => { video.currentTime = 5; });
    await page.click('#cueActions');
    await page.click('#setStart');
    assert.equal(await page.inputValue('#showTime'), '00:00:01.000');
    assert(await page.isDisabled('#undo'));
    await drag(.10, .50);
    assert.equal(await page.inputValue('#showTime'), '00:00:03.000');
    assert.equal(await page.inputValue('#duration'), '6.000');
    await page.click('#draftButton');
    page.once('dialog', dialog => dialog.accept());
    await page.locator('#draftList div').filter({ hasText: 'overlap.srt' }).getByText('Restore').click();
    await waitForText('#draftState', 'Draft restored');
    assert.equal(await page.inputValue('#text'), 'Long');
    assert.equal(await page.inputValue('#showTime'), '00:00:03.000');
    await page.click('#save');

    const session = await page.context().newCDPSession(page);
    const touch = (type, ...points) => session.send('Input.dispatchTouchEvent', {
        type, touchPoints: points.map((point, id) => ({
            x: box.x + point * box.width, y: box.y + box.height / 2, id
        }))
    });
    await page.setInputFiles('#subs', {
        name: 'edges.srt', mimeType: 'text/plain',
        buffer: Buffer.from(`1
00:00:01,000 --> 00:00:04,000
Earlier

2
00:00:04,024 --> 00:00:07,000
Later
`)
    });
    await waitForText('#subname', 'edges.srt');
    const borders = () => page.locator('video').evaluate(video =>
        Array.from(video.textTracks[0].cues, cue => [cue.startTime, cue.endTime]));
    const original = [[1, 4], [4.024, 7]];
    // Press the opposite side of the gap. Direction chooses the edge once.
    await drag(.4, .45);
    assert.deepEqual(await borders(), [[1, 4], [4.524, 7]]);
    await page.click('#undo');
    await drag(.4024, .3524);
    assert.deepEqual(await borders(), [[1, 3.5], [4.024, 7]]);
    await page.click('#undo');
    await page.click('#settings');
    await page.check('#scrubEdges');
    await page.click('#options .primary');
    await page.keyboard.down('Alt');
    await drag(.4, .5);
    await page.keyboard.up('Alt');
    assert.deepEqual(await borders(), [[1, 5], [5.024, 7]]);
    assert.equal(await page.locator('video').evaluate(video => video.currentTime), 5);
    await page.click('#undo');
    assert.deepEqual(await borders(), original);
    assert(await page.isDisabled('#undo'));
    await page.click('#redo');
    assert.deepEqual(await borders(), [[1, 5], [5.024, 7]]);
    await page.click('#undo');
    await touch('touchStart', .4);
    await page.waitForSelector('#edgeGuide');
    await waitForText('#edgeGuide', 'Both');
    await touch('touchMove', .85);
    await page.waitForFunction(() => document.querySelector('video').textTracks[0].cues[1].startTime === 6.9);
    assert.deepEqual(await borders(), [[1, 6.876], [6.9, 7]]);
    await touch('touchCancel');
    await page.waitForSelector('#edgeGuide', { state: 'hidden' });
    assert.deepEqual(await borders(), original);
    assert(await page.isDisabled('#undo'));
    await page.click('#settings');
    await page.uncheck('#scrubEdges');
    await page.click('#options .primary');

    // A pre-existing 50 ms cue cannot be shortened further. Dragging left
    // must not force its end to the right, across the adjacent cue.
    await page.setInputFiles('#subs', {
        name: 'short.srt', mimeType: 'text/plain',
        buffer: Buffer.from('1\n00:00:03,950 --> 00:00:04,000\nShort\n\n2\n00:00:04,024 --> 00:00:07,000\nLater\n')
    });
    await waitForText('#subname', 'short.srt');
    const short = [[3.95, 4], [4.024, 7]];
    await drag(.4, .35);
    assert.deepEqual(await borders(), short);
    await page.keyboard.down('Alt');
    await drag(.4, .35);
    assert.deepEqual(await borders(), short);
    assert(await page.isDisabled('#undo'));
    await drag(.4, .45);
    await page.keyboard.up('Alt');
    assert.deepEqual(await borders(), [[3.95, 4.5], [4.524, 7]]);
    await page.click('#undo');
    assert.deepEqual(await borders(), short);

    await page.setInputFiles('#subs', {
        name: 'editor.srt', mimeType: 'text/plain',
        buffer: Buffer.from(`1
00:00:00,500 --> 00:00:03,000
Hello  wrold

2
00:00:04,000 --> 00:00:07,100
Second cue

3
00:00:08,000 --> 00:00:09,500
A second wrold.
`)
    });
    await waitForText('#subname', '3 cues');
    await page.locator('#grid').tap({ position: { x: 85, y: 98 } });
    await waitForText('#current', '#2 ');
    assert.equal(await page.locator('video').evaluate(video => video.currentTime), 4);
    // A body drag translates both times and commits a single undo step.
    await drag(.55, .60);
    assert.equal(await page.inputValue('#showTime'), '00:00:04.500');
    assert.equal(await page.inputValue('#duration'), '3.100');
    await page.click('#undo');
    assert.equal(await page.inputValue('#showTime'), '00:00:04.000');
    await drag(.55, .98);
    assert.equal(await page.inputValue('#showTime'), '00:00:04.876');
    assert.equal(await page.inputValue('#duration'), '3.100');
    await page.click('#undo');
    await drag(.55, .08);
    assert.equal(await page.inputValue('#showTime'), '00:00:03.024');
    assert.equal(await page.inputValue('#duration'), '3.100');
    await page.click('#undo');

    await touch('touchStart', .55);
    await touch('touchMove', .6);
    await touch('touchEnd');
    await waitForText('#current', '04.500');
    await page.click('#undo');
    await touch('touchStart', .55);
    await touch('touchMove', .6);
    await touch('touchCancel');
    await waitForText('#current', '04.000');
    assert(await page.isDisabled('#undo'));

    await touch('touchStart', .35);
    await touch('touchMove', .38);
    await touch('touchStart', .38, .65);
    await touch('touchMove', .3, .75);
    await touch('touchEnd');
    await page.click('#fit');
    assert(await page.isDisabled('#undo'));
    await drag(.32, .55);
    await waitForText('#subname', '4 cues');
    assert.equal(await page.inputValue('#showTime'), '00:00:03.200');
    assert.equal(await page.inputValue('#duration'), '0.776');
    await page.click('#undo');
    await page.click('#redo');
    await waitForText('#subname', '4 cues');
    await page.click('#undo');
    await touch('touchStart', .38);
    await touch('touchMove', .22);
    await touch('touchEnd');
    await waitForText('#subname', '4 cues');
    assert.equal(await page.inputValue('#showTime'), '00:00:03.024');
    assert.equal(await page.inputValue('#duration'), '0.776');
    await page.click('#undo');
    await touch('touchStart', .35);
    await touch('touchMove', .38);
    await touch('touchCancel');
    assert(await page.isDisabled('#undo'));
    await drag(.35, .357);
    assert(await page.isDisabled('#undo'));

    const action = async id => { await page.click('#cueActions'); await page.click('#' + id); };
    await page.click('#cueActions');
    await page.fill('#cueNumber', '2');
    await page.click('#jump button');
    await waitForText('#current', '#2 ');
    await action('later');
    assert.equal(await page.inputValue('#showTime'), '00:00:04.100');
    await page.click('#undo');
    await page.locator('#timeline').focus();
    await page.keyboard.press('z');
    assert(await page.isEnabled('#fit'));
    const wheel = options => page.dispatchEvent('#timeline', 'wheel', options);
    const factor = await page.innerText('#factor');
    const initial = Number(await page.inputValue('#pan'));
    await wheel({ deltaY: 3, deltaMode: 1 });
    assert(Number(await page.inputValue('#pan')) > initial);
    await wheel({ deltaX: -96 });
    assert(Math.abs(Number(await page.inputValue('#pan')) - initial) < 0.001);
    assert.equal(await page.innerText('#factor'), factor);
    const beforePan = Number(await page.inputValue('#pan'));
    // Zoom exposes the pan slider and shifts the waveform up.
    const zoomed = await page.locator('#timeline').boundingBox();
    const rulerY = zoomed.y + zoomed.height - 8;
    await page.mouse.move(box.x + box.width * .55, rulerY);
    await page.mouse.down();
    await page.mouse.move(box.x + box.width * .35, rulerY, { steps: 5 });
    await page.mouse.up();
    assert(Number(await page.inputValue('#pan')) > beforePan);
    assert(await page.isDisabled('#undo'));
    await page.click('#fit');
    await page.mouse.click(box.x + .5 * box.width, box.y + box.height / 2);
    await action('setStart');
    assert.equal(await page.inputValue('#showTime'), '00:00:05.000');
    await page.click('#undo');
    await action('setEnd');
    assert.equal(await page.inputValue('#duration'), '1.000');
    await action('playCue');
    await page.waitForFunction(() => !document.querySelector('video').paused);
    await page.waitForFunction(() => document.querySelector('video').paused);
    assert(Math.abs(await page.locator('video').evaluate(v => v.currentTime) - 5) < .05);
    await action('loopCue');
    await page.waitForFunction(() => document.querySelector('video').currentTime > 4.65);
    await page.waitForFunction(() => document.querySelector('video').currentTime < 4.5);
    await action('loopCue');
    assert(await page.locator('video').evaluate(v => v.paused));
    await page.click('#undo');
    await drag(.4, .45);
    await waitForText('#current', '04.50');
    await drag(.71, .95);
    await waitForText('#current', '07.976');
    await page.click('#undo');
    await waitForText('#current', '07.100');
    await page.click('#redo');
    await waitForText('#current', '07.976');
    await page.fill('#duration', '2.500');
    await page.press('#duration', 'Enter');
    await waitForText('#current', '07.00');
    await page.fill('#text', 'Two parts');
    await page.locator('#text').evaluate(field => field.setSelectionRange(3, 3));
    await page.click('#splitCue');
    await waitForText('#subname', '4 cues');
    assert.equal(await page.inputValue('#text'), 'Two');
    await page.click('#merge');
    await waitForText('#subname', '3 cues');
    assert.equal(await page.inputValue('#text'), 'Two\nparts');
    await tool('adjust');
    await page.selectOption('#direction', '-1');
    await page.fill('#offset', '1');
    assert(await page.isDisabled('#applyBatch'));
    await page.fill('#offset', '0.25');
    await page.click('#applyBatch');
    await waitForText('#current', '00.250');
    await page.click('#undo');
    await waitForText('#current', '00.500');
    await tool('fix');
    await page.click('#applyBatch');
    assert.equal(await page.inputValue('#text'), 'Hello wrold');
    await tool('spell');
    await waitForText('#suggestions', 'world');
    await page.fill('#replacement', 'world');
    await page.click('#applyBatch');
    const [download] = await Promise.all([page.waitForEvent('download'), page.click('#save')]);
    const result = readFileSync(await download.path(), 'utf8');
    assert(result.includes('Hello world') && result.includes('A second world.'));
    await page.setInputFiles('#subs', {
        name: 'tools.srt', mimeType: 'text/plain',
        buffer: Buffer.from(`1
00:00:01,000 --> 00:00:02,000
<i>One</i>
two

2
00:00:03,000 --> 00:00:06,000
This is a very long line of dialogue that should really be split into two lines.
`)
    });
    await waitForText('#subname', 'tools.srt');
    for (const [id, expected] of [['balance', /dialogue\n/], ['unbreak', /One<\/i> two/],
        ['strip', /One\ntwo/], ['casing', /<i>ONE<\/i>/], ['convert', /01\.042/]]) {
        await tool(id);
        const preview = await page.locator('#changes ins').allTextContents();
        assert.match(preview.join(' '), expected, id + ' preview ' + preview);
        await page.click('#applyBatch');
        assert(await page.isEnabled('#undo'));
        await page.click('#undo');
        assert(await page.isDisabled('#undo'));
    }
    await page.setViewportSize({ width: 768, height: 1024 });
    await page.click('#settings');
    await page.selectOption('#theme', '2');
    await page.selectOption('#profile', { label: 'Netflix (English)' });
    await page.fill('#chars', '8');
    await page.click('#options .primary');
    await page.waitForSelector('#issues:enabled');
    assert(await page.evaluate(() => document.body.scrollWidth <= innerWidth && document.body.scrollHeight <= innerHeight));
    await page.click('[data-view="list"]');
    await page.reload();
    await ready();
    assert.equal(await page.getAttribute('#workspace', 'data-layout'), 'list');
    assert.equal(await page.getAttribute('html', 'data-theme'), '2');
    await page.click('#settings');
    assert.equal(await page.inputValue('#chars'), '8');
    await page.click('#cancel');
    await page.setInputFiles('#subs', join(__dirname, '../../../tests/seconv/Fixtures/sample.sup'));
    await waitForText('#subname', 'sample.sup');
    assert.match(await page.inputValue('#text'), /Market Prices/);
    assert.equal(await page.locator('#saveVtt').count(), 0);

    // Simulate Safari versions without WebCodecs audio in workers. Keep the
    // actual Web Audio decoder and peak generation in the test.
    await page.route(/\/peaks\.js(\?.*)?$/, async route => {
        const response = await route.fetch();
        await route.fulfill({ response, body: 'self.AudioDecoder = undefined;\n' + await response.text() });
    });
    await page.reload();
    await ready();
    await page.evaluate(() => {
        const original = OfflineAudioContext.prototype.decodeAudioData;
        OfflineAudioContext.prototype.decodeAudioData = function (...args) {
            window.usedWebAudio = true;
            return original.apply(this, args);
        };
    });
    await page.setInputFiles('#file', clip);
    await waitForText('#status', 'Waveform ready');
    assert(await page.evaluate(() => window.usedWebAudio));
    const overflow = await page.evaluate(async () => {
        const { provideAudio } = await import('./web-audio.js');
        // Simulate an underestimated stereo track without allocating a large buffer.
        OfflineAudioContext.prototype.decodeAudioData = async () => ({
            numberOfChannels: 2, length: 8388609, sampleRate: 16000
        });
        let response;
        const job = { postMessage: value => { response = value; } };
        await provideAudio(job, new File([], 'short.mp4'), 1, 1, () => true);
        return response.error;
    });
    assert.match(overflow, /Too large for Web Audio/);
    assert.deepEqual(errors, []);
}

(async () => {
    const browser = await chromium.launch({ channel: 'chrome', args: ['--enable-unsafe-swiftshader'] });
    const directory = mkdtempSync(join(tmpdir(), 'se-browser-'));
    try {
        // Let page.route override peaks.js for the Web Audio fallback check.
        const page = await browser.newPage({ serviceWorkers: 'block', viewport: { width: 1024, height: 768 }, hasTouch: true });
        await run(page, directory);
        console.log('Browser editing checks passed.');
    } finally {
        await browser.close();
        rmSync(directory, { recursive: true, force: true });
    }
})().catch(error => { console.error(error); process.exitCode = 1; });
