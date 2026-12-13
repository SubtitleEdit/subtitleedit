const { copyFileSync } = require('node:fs');

copyFileSync('node_modules/mediabunny/dist/bundles/mediabunny.min.mjs', 'wwwroot/mediabunny.min.mjs');
copyFileSync('node_modules/mediabunny/LICENSE', 'wwwroot/mediabunny-license.txt');

const transformers = 'node_modules/@huggingface/transformers';
for (const file of ['transformers.min.js', 'ort-wasm-simd-threaded.jsep.mjs', 'ort-wasm-simd-threaded.jsep.wasm']) {
    copyFileSync(transformers + '/dist/' + file, 'wwwroot/' + file);
}
copyFileSync(transformers + '/LICENSE', 'wwwroot/transformers-license.txt');
copyFileSync('../ui/Assets/SE.png', 'wwwroot/SE.png');
