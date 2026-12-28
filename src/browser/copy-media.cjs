const { copyFileSync, existsSync, readFileSync, writeFileSync } = require('node:fs');

copyFileSync('node_modules/mediabunny/dist/bundles/mediabunny.min.mjs', 'wwwroot/mediabunny.min.mjs');
copyFileSync('node_modules/mediabunny/LICENSE', 'wwwroot/mediabunny-license.txt');

const transformers = 'node_modules/@huggingface/transformers';
copyFileSync(transformers + '/dist/transformers.min.js', 'wwwroot/transformers.min.js');
// Transformers.js 4 ships the runtime separately. Keep the loader and binary on the same version.
for (const file of ['ort-wasm-simd-threaded.jsep.mjs', 'ort-wasm-simd-threaded.jsep.wasm']) {
    copyFileSync('node_modules/onnxruntime-web/dist/' + file, 'wwwroot/' + file);
}
copyFileSync(transformers + '/LICENSE', 'wwwroot/transformers-license.txt');
copyFileSync('../ui/Assets/SE.png', 'wwwroot/SE.png');

// Keep the font on the editor's origin so opening subtitles contacts no font service.
const { createHash } = require('node:crypto');
const { setTimeout: delay } = require('node:timers/promises');
const noto = 'https://raw.githubusercontent.com/notofonts/noto-cjk/f8d157532fbfaeda587e826d4cd5b21a49186f7c/Sans/';
async function copyNoto(source, name, sha256) {
    const path = 'wwwroot/' + name;
    const hash = bytes => createHash('sha256').update(bytes).digest('hex');
    if (existsSync(path) && hash(readFileSync(path)) === sha256) return;
    let response = await fetch(noto + source);
    // The pinned font and license can briefly return 503 on a clean install.
    for (const backoff of [1, 2]) {
        if (![502, 503, 504].includes(response.status)) break;
        const retryAfter = Number(response.headers.get('Retry-After'));
        if (!Number.isFinite(retryAfter) || retryAfter < 0 || retryAfter > 10) break;
        await response.body?.cancel();
        await delay(Math.max(backoff, retryAfter) * 1000);
        response = await fetch(noto + source);
    }
    if (!response.ok) throw new Error('Could not download ' + name + ' (' + response.status + ')');
    const bytes = Buffer.from(await response.arrayBuffer());
    if (hash(bytes) !== sha256) throw new Error('Unexpected checksum for ' + name);
    writeFileSync(path, bytes);
}
Promise.all([
    copyNoto('OTF/TraditionalChinese/NotoSansCJKtc-Regular.otf', 'NotoSansCJKtc-Regular.otf',
        'dce08bd4fd91aa8aa76ed8fea4b694c2dfb8550f67871e326843212ddbeb88b4'),
    copyNoto('LICENSE', 'noto-cjk-license.txt',
        '6a73f9541c2de74158c0e7cf6b0a58ef774f5a780bf191f2d7ec9cc53efe2bf2')
]).catch(error => { console.error(error); process.exitCode = 1; });
