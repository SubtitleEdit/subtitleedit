import { audioSamples } from './audio-samples.js';
import { ALL_FORMATS, BlobSource, Input } from './mediabunny.min.mjs';
import { env, pipeline } from './transformers.min.js';

env.allowLocalModels = false;
env.backends.onnx.wasm.wasmPaths = {
    mjs: new URL('./ort-wasm-simd-threaded.jsep.mjs', import.meta.url).href,
    wasm: new URL('./ort-wasm-simd-threaded.jsep.wasm', import.meta.url).href
};
env.backends.onnx.wasm.numThreads = 1;

const rate = 16000;
const seconds = 25;

// Decode only one window at a time. Audio timestamps include track offsets and gaps.
async function* windows(samples, duration) {
    let origin = 0;
    let audio = new Float32Array(seconds * rate);
    let plane = new Float32Array(0);
    for await (const sample of samples) {
        try {
            const { numberOfChannels, numberOfFrames, sampleRate, timestamp } = sample;
            if (plane.length < numberOfFrames) plane = new Float32Array(numberOfFrames);
            const mono = new Float32Array(numberOfFrames);
            for (let channel = 0; channel < numberOfChannels; channel++) {
                sample.copyTo(plane, { planeIndex: channel, format: 'f32-planar' });
                for (let i = 0; i < numberOfFrames; i++) mono[i] += plane[i] / numberOfChannels;
            }
            // At or above 16 kHz, average the inputs that fall in each output slot. Below it,
            // interpolate so every slot gets a value at the original level.
            const ratio = sampleRate / rate;
            const offset = timestamp * rate;
            const upsample = ratio < 1;
            const first = upsample ? Math.ceil(offset) : 0;
            const count = upsample ? Math.max(0, Math.ceil(offset + numberOfFrames / ratio) - first) : numberOfFrames;
            for (let k = 0; k < count; k++) {
                let index, value;
                if (upsample) {
                    index = first + k;
                    const position = (index - offset) * ratio;
                    const j = Math.floor(position);
                    if (j >= numberOfFrames) break;
                    const next = Math.min(j + 1, numberOfFrames - 1);
                    value = mono[j] + (mono[next] - mono[j]) * (position - j);
                } else {
                    // The epsilon keeps rounding from putting ratio + 1 inputs in one slot.
                    index = Math.floor(offset + k / ratio + 1e-6);
                    value = mono[k] / ratio;
                }
                if (index < origin || index >= duration * rate) continue;
                while (index >= origin + audio.length) {
                    yield { audio, start: origin / rate };
                    origin += audio.length;
                    audio = new Float32Array(seconds * rate);
                }
                audio[index - origin] += value;
            }
        } finally {
            sample.close();
        }
    }
    yield { audio: audio.subarray(0, Math.ceil(duration * rate) - origin), start: origin / rate };
}

self.onmessage = async ({ data: { file, duration, language } }) => {
    const input = new Input({ source: new BlobSource(file), formats: ALL_FORMATS });
    try {
        const samples = await audioSamples(input, duration);
        const transcribe = await pipeline('automatic-speech-recognition', 'onnx-community/whisper-tiny', {
            device: 'wasm', dtype: 'q8',
            progress_callback: event => {
                if (event.status === 'progress' && event.total > 1000000) {
                    postMessage({ status: 'Loading ' + (event.file.includes('encoder') ? 'encoder' : 'decoder') +
                        ' · ' + Math.floor(event.progress) + '%' });
                }
            }
        });
        const cues = [];
        for await (const { audio, start } of windows(samples, duration)) {
            postMessage({ status: 'Transcribing · ' + Math.floor(start / duration * 100) + '%' });
            if (!audio.some(value => Math.abs(value) > 0.002)) continue;
            const result = await transcribe(audio, {
                return_timestamps: true, task: 'transcribe', ...(language ? { language } : {})
            });
            for (const chunk of result.chunks) {
                const text = chunk.text.trim();
                const from = Math.max(start + (chunk.timestamp[0] ?? 0), cues.at(-1)?.end ?? 0);
                const end = Math.min(start + (chunk.timestamp[1] ?? seconds), start + seconds, duration);
                if (text && end > from) cues.push({ start: from, end, text });
            }
        }
        postMessage({ cues });
    } catch (error) {
        postMessage({ error: error.message });
    } finally {
        input.dispose();
    }
};
