const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { chromium } = require('playwright-core');

async function run(page) {
    const errors = [];
    page.on('pageerror', e => { errors.push(e.message); console.error(e.message.slice(0, 200)); });
    page.on('dialog', dialog => dialog.accept());
    const ready = () => page.waitForSelector('#open:enabled');
    const wait = (selector, value) => page.waitForFunction(([selector, value]) =>
        document.querySelector(selector).textContent.includes(value), [selector, value]);
    const file = async id => { await page.click('#fileActions'); await page.click('#' + id); };
    const cue = async id => { await page.click('#cueActions'); await page.click('#' + id); };
    const load = async (name, buffer) => {
        await page.setInputFiles('#subs', { name, mimeType: 'text/plain', buffer: Buffer.from(buffer) });
        await wait('#subname', name);
    };
    await page.goto(process.argv[2] || 'http://127.0.0.1:5188/');
    await ready();
    assert((await page.getAttribute('#subs', 'accept')).split(',').includes('.srt'));
    page.setDefaultTimeout(7500);
    await file('newDocument');
    await cue('bookmark');
    await page.fill('#text', 'First line');
    await page.press('#text', 'Alt+Enter');
    await page.fill('#text', 'Uncommitted second line');
    await wait('#draftState', 'Autosaved');
    await page.reload();
    await ready();
    await page.click('#draftButton');
    await page.click('#draftList button:first-of-type');
    await wait('#subname', '2 cues');
    assert.equal(await page.inputValue('#text'), 'Uncommitted second line');
    await page.click('#previous');
    assert.equal(await page.inputValue('#text'), 'First line');
    await page.click('#cueActions');
    assert.equal(await page.innerText('#bookmark'), 'Remove bookmark');
    await page.keyboard.press('Escape');
    await page.click('#draftButton');
    await page.click('#draftList button:last-of-type');
    await wait('#draftList', 'No local drafts');
    await page.click('#closeDrafts');
    await page.click('#next');
    await cue('duplicate');
    await wait('#subname', '3 cues');
    await cue('mergePrevious');
    await wait('#subname', '2 cues');
    await file('browse');
    await page.fill('#filterText', 'first');
    await page.click('#foundList button');
    await wait('#current', '#1 ');
    await file('statistics');
    await wait('#stats', 'Characters');
    await page.click('#statsDialog button');
    await file('toggleCaptions');
    assert.equal(await page.locator('video').evaluate(v => v.textTracks[0].mode), 'hidden');
    await file('toggleCaptions');
    console.log('Recovery and editing passed');

    await page.evaluate(() => localStorage.setItem('subtitleEdit.draft.v1.empty',
        JSON.stringify({ name: 'empty.srt', sources: [], times: [] })));
    await page.click('#draftButton');
    await page.locator('#draftList div').filter({ hasText: 'empty.srt' }).getByText('Restore').click();
    await wait('#draftMessage', 'Could not restore');
    await page.click('#closeDrafts');
    assert.equal(await page.inputValue('#text'), 'First line');
    await page.click('#undo');
    await wait('#subname', '3 cues');

    await load('limit.srt', '1\n00:59:58,000 --> 01:00:00,000\nAt the limit\n');
    await page.click('#tools');
    await page.click('#convert');
    await page.fill('#fromFps', '24');
    await page.fill('#toFps', '1');
    assert(await page.isEnabled('#applyBatch'));
    await page.fill('#fromFps', '30');
    await wait('#summary', '24 hours');
    assert(await page.isDisabled('#applyBatch'));
    await page.click('#closeBatch');
    console.log('Empty draft rejection and frame rate limits passed');

    await load('review.srt', `1
00:00:01,000 --> 00:00:01,400
Hello

2
00:00:01,500 --> 00:00:03,000
Hello

3
00:00:03,100 --> 00:00:04,000
Hello

4
00:00:05,000 --> 00:00:06,000
[Door closes]

5
00:00:07,000 --> 00:00:08,000
[Quietly] Goodbye
`);
    await page.keyboard.press('F8');
    await wait('#current', '#3 ');
    await page.keyboard.press('Shift+F8');
    await wait('#current', '#1 ');
    for (const [id, count, sample] of [['sync', 5, '09.000'], ['limits', 5, '01.476'], ['bridge', 5, '01.476'],
        ['duplicates', 3, 'Remove cue'], ['descriptions', 4, 'Goodbye']]) {
        await page.click('#tools');
        await page.click('#' + id);
        if (id === 'sync') await page.fill('#syncLast', '9');
        assert((await page.innerText('#changes')).includes(sample), id + ' ' + await page.innerText('#summary'));
        await page.click('#applyBatch');
        await wait('#subname', count + ' cues');
        await page.click('#undo');
        await wait('#subname', '5 cues');
        assert.equal(await page.locator('video').evaluate(v =>
            Array.from(v.textTracks[0].cues, c => c.text).join('|')), 'Hello|Hello|Hello|[Door closes]|[Quietly] Goodbye');
    }
    console.log('Batch tools passed');
    const tool = async id => { await page.click('#tools'); await page.click('#' + id); };
    const times = () => page.locator('video').evaluate(v => Array.from(v.textTracks[0].cues, c => c.endTime));
    await tool('durations');
    await page.selectOption('#scope', 'range');
    await page.fill('#rangeFirst', '2');
    await page.fill('#rangeLast', '3');
    await page.selectOption('#durationMethod', 'percent');
    await page.fill('#durationValue', '50');
    await page.click('#applyBatch');
    assert.deepEqual(await times(), [1.4, 2.25, 3.55, 6, 8]);
    await page.click('#undo');
    assert.deepEqual(await times(), [1.4, 3, 4, 6, 8]);
    await tool('durations');
    await page.selectOption('#scope', 'current');
    await page.selectOption('#durationMethod', 'reading');
    await page.click('#applyBatch');
    assert.deepEqual(await times(), [1.4, 2.5, 4, 6, 8]);
    await page.click('#undo');
    await tool('adjust');
    await page.selectOption('#scope', 'current');
    await page.fill('#offset', '0.5');
    assert(await page.isDisabled('#applyBatch'));
    await page.fill('#offset', '0.05');
    await page.click('#applyBatch');
    assert.deepEqual(await times(), [1.4, 3.05, 4, 6, 8]);
    await page.click('#undo');
    await tool('minimumGap');
    await page.fill('#gapLimit', '200');
    await page.click('#applyBatch');
    assert.deepEqual(await times(), [1.3, 2.9, 4, 6, 8]);
    await page.click('#undo');
    await page.click('#next');
    await page.click('#next');
    await wait('#current', '#3 ');
    await cue('bookmark');
    await tool('duplicates');
    await page.selectOption('#scope', 'range');
    await page.fill('#rangeFirst', '2');
    await page.fill('#rangeLast', '3');
    await page.click('#applyBatch');
    assert.deepEqual(await times(), [1.4, 4, 6, 8]);
    await page.click('#cueActions');
    assert.equal(await page.innerText('#bookmark'), 'Remove bookmark');
    await page.keyboard.press('Escape');
    await page.click('#undo');
    assert.deepEqual(await times(), [1.4, 3, 4, 6, 8]);
    await page.keyboard.press('F2');
    await wait('#current', '#3 ');
    console.log('Cue ranges, duration changes and minimum gaps passed');
    await load('plain.srt', `1
00:00:01,000 --> 00:00:02,200
One
Line

2
00:00:03,000 --> 00:00:04,000
Hello world
`);
    const labels = await page.locator('#fileFormat option').allTextContents();
    assert(labels.length >= 24);
    for (const [index, label] of labels.entries()) {
        await file('saveAs');
        await page.selectOption('#fileFormat', String(index));
        await page.fill('#exportName', 'sample' + index);
        const [download] = await Promise.all([page.waitForEvent('download'), page.click('#exportForm .primary')]);
        const bytes = readFileSync(await download.path());
        await load(download.suggestedFilename(), bytes);
        const cues = await page.locator('video').evaluate(v =>
            Array.from(v.textTracks[0].cues, c => [c.startTime, c.endTime, c.text.replace(/\s+/g, ' ')]));
        assert.deepEqual(cues, [[1, 2.2, 'One Line'], [3, 4, 'Hello world']], label);
        assert(label.startsWith(await page.innerText('#sourceFormat')), label);
    }
    console.log(labels.length + ' export and import checks passed');
    assert.equal(await page.innerText('#save'), 'Save SRT');
    await page.click('#settings');
    assert.equal(await page.locator('#defaultFormat option').count(), labels.length);
    await page.selectOption('#defaultFormat', 'WebVTT');
    await page.click('#options .primary');
    assert.equal(await page.innerText('#save'), 'Save VTT');
    const [quick] = await Promise.all([page.waitForEvent('download'), page.click('#save')]);
    assert.match(quick.suggestedFilename(), /\.vtt$/);
    assert.match(readFileSync(await quick.path(), 'utf8'), /^WEBVTT/);
    await page.reload();
    await ready();
    assert.equal(await page.innerText('#save'), 'Save VTT');
    assert.equal(await page.innerText('#untitled'), 'Untitled.vtt');
    await file('newDocument');
    await file('saveAs');
    assert.equal(await page.inputValue('#fileFormat'), '1');
    await page.click('#cancelSave');
    await load('quick.srt', '1\n00:00:01,000 --> 00:00:03,000\nSaved text\n');
    const [keyboard] = await Promise.all([page.waitForEvent('download'), page.keyboard.press('Meta+s')]);
    assert.equal(keyboard.suggestedFilename(), 'quick.edited.vtt');
    assert.match(readFileSync(await keyboard.path(), 'utf8'), /Saved text/);
    await page.click('#settings');
    await page.click('#reset');
    assert.equal(await page.inputValue('#defaultFormat'), 'SubRip');
    await page.click('#cancel');
    assert.equal(await page.innerText('#save'), 'Save VTT');
    console.log('Default format and keyboard save passed');
    await load('legacy.srt', Buffer.from('1\n00:00:00,500 --> 00:00:02,100\nCafé\n', 'latin1'));
    assert.equal(await page.inputValue('#text'), 'Café');
    await page.click('#settings');
    await page.fill('#fps', '24');
    await page.click('#options .primary');
    await load('frames.sub', '{24}{48}Frame check\n');
    assert.equal(await page.inputValue('#showTime'), '00:00:01.000');
    assert.equal(await page.inputValue('#duration'), '1.000');
    await file('saveAs');
    await page.fill('#exportFps', '30');
    await page.check('#bom');
    await page.selectOption('#endings', 'crlf');
    const [frameFile] = await Promise.all([page.waitForEvent('download'), page.click('#exportForm .primary')]);
    assert.match(readFileSync(await frameFile.path(), 'utf8'), /^\uFEFF\{30\}\{60\}Frame check/);
    await page.evaluate(() => {
        const original = Storage.prototype.setItem;
        Storage.prototype.setItem = function(key, value) {
            if (key.startsWith('subtitleEdit.draft.')) throw new DOMException('Full', 'QuotaExceededError');
            original.call(this, key, value);
        };
    });
    await page.fill('#text', 'Keep this text even with storage full');
    await wait('#draftState', 'unavailable');
    assert.equal(await page.inputValue('#text'), 'Keep this text even with storage full');
    console.log('Legacy encoding, frame rates and storage failure passed');
    assert.deepEqual(errors, []);
}

async function checkIpadPicker(browser) {
    // Intercept the font request directly, without the packaged offline cache.
    const page = await browser.newPage({ hasTouch: true, serviceWorkers: 'block' });
    await page.addInitScript(() => {
        Object.defineProperty(navigator, 'platform', { value: 'MacIntel' });
        Object.defineProperty(navigator, 'maxTouchPoints', { value: 5 });
    });
    await page.goto(process.argv[2] || 'http://127.0.0.1:5188/');
    await page.waitForSelector('#open:enabled');
    const font = '**/NotoSansCJKtc-Regular.otf';
    let releaseFont;
    const pending = new Promise(resolve => { releaseFont = resolve; });
    await page.route(font, async route => { await pending; await route.continue(); });
    const requested = page.waitForRequest(font);
    const [chooser] = await Promise.all([page.waitForEvent('filechooser'), page.click('#load')]);
    assert.equal(await chooser.element().getAttribute('accept'), null);
    const text = '繁體中文 / 简体中文';
    await chooser.setFiles({ name: 'Traditional.SRT', mimeType: 'application/octet-stream',
        buffer: Buffer.from('1\n00:00:00,500 --> 00:00:03,000\n' + text + '\n') });
    await page.waitForFunction(value => document.querySelector('#text').value === value, text);
    // Check Avalonia repaints an already visible row when the font arrives.
    await requested;
    const grid = page.locator('#grid');
    const before = await grid.screenshot();
    const response = page.waitForResponse(font);
    releaseFont();
    assert.ok((await response).ok());
    const deadline = Date.now() + 10000;
    while ((await grid.screenshot()).equals(before)) {
        assert.ok(Date.now() < deadline, 'Grid did not redraw after loading the CJK font');
    }
    await page.setInputFiles('#subs', { name: 'wrong.mp4', mimeType: 'video/mp4', buffer: Buffer.alloc(0) });
    await page.waitForFunction(() => document.querySelector('#status').textContent.includes('Open video'));
    assert.equal(await page.inputValue('#text'), text);
    // Finish an asynchronous iPad save after a newer edit. Only the exported revision was saved.
    await page.evaluate(() => {
        Object.defineProperty(navigator, 'standalone', { value: true });
        navigator.canShare = () => true;
        navigator.share = ({ files }) => new Promise(resolve => {
            window.sharedFile = files[0];
            window.completeShare = resolve;
        });
    });
    await page.click('#save');
    assert.match(await page.evaluate(() => window.sharedFile.name), /\.srt$/i);
    await page.fill('#text', '新的字幕');
    await page.press('#text', 'Tab');
    await page.evaluate(() => window.completeShare());
    assert.match(await page.textContent('#subname'), /\*$/);
    await page.click('#save');
    await page.evaluate(() => window.completeShare());
    assert.doesNotMatch(await page.textContent('#subname'), /\*$/);
    console.log('iPad picker, UTF-8 SRT, unsupported file handling and share sheet saves passed');
}

(async () => {
    const browser = await chromium.launch({ channel: 'chrome', args: ['--enable-unsafe-swiftshader'] });
    try {
        await run(await browser.newPage({ viewport: { width: 820, height: 1080 }, hasTouch: true }));
        await checkIpadPicker(browser);
    } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
