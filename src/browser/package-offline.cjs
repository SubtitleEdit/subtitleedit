const { createHash } = require('node:crypto');
const { readFileSync, readdirSync, writeFileSync } = require('node:fs');
const { join } = require('node:path');
const sharp = require('sharp');

const root = process.argv[2];
async function build() {
    for (const size of [192, 512]) {
        await sharp(join(root, 'SE.png')).resize(size, size).toFile(join(root, 'icon-' + size + '.png'));
    }

    // Hash the final published files, including SDK-fingerprinted runtime and worker imports.
    const files = readdirSync(root, { recursive: true, withFileTypes: true })
        .filter(entry => entry.isFile())
        .map(entry => join(entry.parentPath, entry.name).slice(root.length + 1).replaceAll('\\', '/'))
        .filter(name => /\.(js|mjs|wasm|dat|json|otf|css|html|png|webmanifest)$/.test(name))
        .filter(name => !/^(offline-worker\.js|ort-wasm-|transformers\.min\.js|speech\.js|avalonia-sw\.js)/.test(name))
        .sort();
    const assets = {};
    let bytes = 0;
    for (const file of files) {
        const content = readFileSync(join(root, file));
        bytes += content.length;
        assets[file] = 'sha256-' + createHash('sha256').update(content).digest('base64');
    }
    const source = readFileSync('offline-worker.js', 'utf8');
    const version = createHash('sha256').update(source).update(JSON.stringify(assets)).digest('hex');
    writeFileSync(join(root, 'offline-worker.js'),
        'const version = "' + version + '";\nconst assets = ' + JSON.stringify(assets) + ';\n' + source);
    console.log('Offline editor includes ' + files.length + ' files (' + Math.ceil(bytes / 1048576) + ' MiB)');
}
build().catch(error => { console.error(error); process.exitCode = 1; });
