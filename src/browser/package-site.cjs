// Build in a fresh directory so retired fingerprinted assemblies never enter the archive.
const { execFileSync } = require('node:child_process');
const { copyFileSync, existsSync, readFileSync, readdirSync, mkdtempSync, rmSync, writeFileSync } = require('node:fs');
const { createHash } = require('node:crypto');
const { brotliCompressSync, gzipSync } = require('node:zlib');
const { tmpdir } = require('node:os');
const { join } = require('node:path');

// Keep HTML, editor modules and worker imports in sync across Pages deployments.
// The SDK already fingerprints the runtime. Workers don't use the page's import map.
function versionEditorAssets(root) {
    const scripts = readdirSync(root).filter(name => name.endsWith('.js') && !name.endsWith('.min.js')).sort();
    const assets = new Set([...scripts, 'app.css']);
    const hash = createHash('sha256');
    for (const name of assets) hash.update(name).update(readFileSync(join(root, name)));
    const version = hash.digest('hex').slice(0, 12);
    for (const name of ['index.html', ...scripts]) {
        const path = join(root, name);
        const source = readFileSync(path, 'utf8');
        const updated = source.replace('<!-- packaged-offline -->',
            '<link rel="manifest" href="./manifest.webmanifest">').replace(/(['"])\.\/([\w.-]+)\1/g, (match, quote, asset) =>
            assets.has(asset) ? quote + './' + asset + '?v=' + version + quote : match);
        if (updated === source) continue;
        writeFileSync(path, updated);
        if (existsSync(path + '.br')) writeFileSync(path + '.br', brotliCompressSync(updated));
        if (existsSync(path + '.gz')) writeFileSync(path + '.gz', gzipSync(updated));
    }
}

const stage = mkdtempSync(join(tmpdir(), 'subtitle-edit-publish-'));
try {
    execFileSync('dotnet', ['publish', 'Browser.csproj', '-c', 'Release', '-o', stage], { stdio: 'inherit' });
    const root = join(stage, 'wwwroot');
    const index = readFileSync(join(root, 'index.html'), 'utf8');
    const runtime = index.match(/href="(_framework\/dotnet[^"]*\.js)"/)?.[1];
    if (!runtime) throw new Error('Missing WebAssembly runtime in index.html');
    for (const asset of [runtime, 'NotoSansCJKtc-Regular.otf', 'noto-cjk-license.txt', 'frame-index.js', 'mediabunny.min.mjs',
        'transformers.min.js', 'ort-wasm-simd-threaded.jsep.mjs', 'ort-wasm-simd-threaded.jsep.wasm']) {
        if (!existsSync(join(root, asset))) throw new Error('Missing published asset ' + asset);
    }
    versionEditorAssets(root);
    copyFileSync('../../LICENSE', join(root, 'LICENSE.txt'));
    writeFileSync(join(root, '.nojekyll'), '');
    execFileSync(process.execPath, ['package-offline.cjs', root], { stdio: 'inherit' });
    const zip = join(stage, 'subtitle-edit-web.zip');
    execFileSync('zip', ['-q', '-r', zip, '.'], { cwd: root });
    copyFileSync(zip, 'bin/subtitle-edit-web.zip');
    console.log('Static site built in bin/subtitle-edit-web.zip');
} finally { rmSync(stage, { recursive: true, force: true }); }
