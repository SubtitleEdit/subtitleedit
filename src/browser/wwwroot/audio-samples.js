import { AudioSample, AudioSampleSink } from './mediabunny.min.mjs';

export async function audioSamples(input, duration) {
    const track = await input.getPrimaryAudioTrack();
    if (!track) throw new Error('No audio track in this video.');
    if (await track.canDecode()) return new AudioSampleSink(track).samples();

    const channels = await track.getNumberOfChannels();
    const start = await track.getFirstTimestamp();
    // Each worker handles one job. Its next message is the window's Web Audio response.
    self.onmessage = null;
    const response = new Promise(resolve => {
        self.addEventListener('message', event => resolve(event.data), { once: true });
    });
    postMessage({ webAudio: true, channels });
    const { data, numberOfChannels, sampleRate, error } = await response;
    if (error) throw new Error(error);
    const length = data.length / numberOfChannels;
    // Some decoders already include the leading silence in the decoded duration.
    const offset = start > 0 && length / sampleRate + start <= duration + 0.05 ? start : 0;
    return samples(data, length, numberOfChannels, sampleRate, offset);
}

// Keep the existing peak and speech loops bounded to small working buffers.
function* samples(data, length, numberOfChannels, sampleRate, offset) {
    for (let first = 0; first < length; first += sampleRate) {
        const frames = Math.min(sampleRate, length - first);
        const block = new Float32Array(frames * numberOfChannels);
        for (let i = 0; i < numberOfChannels; i++) {
            const index = i * length + first;
            block.set(data.subarray(index, index + frames), i * frames);
        }
        yield new AudioSample({ data: block, format: 'f32-planar', numberOfChannels,
            sampleRate, timestamp: offset + first / sampleRate });
    }
}
