import { ALL_FORMATS, AudioSampleSink, BlobSource, Input } from './mediabunny.min.mjs';
import { env, pipeline } from './transformers.min.js';

env.allowLocalModels = false;
env.backends.onnx.wasm.wasmPaths = new URL('./', self.location.href).href;
env.backends.onnx.wasm.numThreads = 1;

const rate = 16000;
const seconds = 25;

// Decode only one window at a time. Audio timestamps include track offsets and gaps.
async function* windows(track, duration) {
    let origin = 0;
    let audio = new Float32Array(seconds * rate);
    let plane = new Float32Array(0);
    for await (const sample of new AudioSampleSink(track).samples()) {
        try {
            const { numberOfChannels, numberOfFrames, sampleRate, timestamp } = sample;
            if (plane.length < numberOfFrames) plane = new Float32Array(numberOfFrames);
            const mono = new Float32Array(numberOfFrames);
            for (let channel = 0; channel < numberOfChannels; channel++) {
                sample.copyTo(plane, { planeIndex: channel, format: 'f32-planar' });
                for (let i = 0; i < numberOfFrames; i++) mono[i] += plane[i] / numberOfChannels;
            }
            const ratio = sampleRate / rate;
            for (let i = 0; i < numberOfFrames; i++) {
                const index = Math.floor(timestamp * rate + i / ratio);
                if (index < origin || index >= duration * rate) continue;
                while (index >= origin + audio.length) {
                    yield { audio, start: origin / rate };
                    origin += audio.length;
                    audio = new Float32Array(seconds * rate);
                }
                audio[index - origin] += mono[i] / ratio;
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
        const track = await input.getPrimaryAudioTrack();
        if (!track || !await track.canDecode()) throw new Error('No decodable audio track.');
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
        for await (const { audio, start } of windows(track, duration)) {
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
