// Build in a fresh directory so retired fingerprinted assemblies never enter the archive.
const { execFileSync } = require('node:child_process');
const { copyFileSync, existsSync, readFileSync, mkdtempSync, rmSync, writeFileSync } = require('node:fs');
const { tmpdir } = require('node:os');
const { join } = require('node:path');

const stage = mkdtempSync(join(tmpdir(), 'subtitle-edit-publish-'));
try {
    execFileSync('dotnet', ['publish', 'Browser.csproj', '-c', 'Release', '-o', stage], { stdio: 'inherit' });
    const root = join(stage, 'wwwroot');
    const index = readFileSync(join(root, 'index.html'), 'utf8');
    const runtime = index.match(/href="(_framework\/dotnet[^"]*\.js)"/)?.[1];
    if (!runtime) throw new Error('Missing WebAssembly runtime in index.html');
    for (const asset of [runtime, 'frame-index.js', 'mediabunny.min.mjs',
        'transformers.min.js', 'ort-wasm-simd-threaded.jsep.wasm']) {
        if (!existsSync(join(root, asset))) throw new Error('Missing published asset ' + asset);
    }
    copyFileSync('../../LICENSE', join(root, 'LICENSE.txt'));
    writeFileSync(join(root, '.nojekyll'), '');
    const zip = join(stage, 'subtitle-edit-web.zip');
    execFileSync('zip', ['-q', '-r', zip, '.'], { cwd: root });
    copyFileSync(zip, 'bin/subtitle-edit-web.zip');
    console.log('Static site built in bin/subtitle-edit-web.zip');
} finally { rmSync(stage, { recursive: true, force: true }); }
