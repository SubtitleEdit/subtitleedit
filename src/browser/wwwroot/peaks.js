import { ALL_FORMATS, AudioSampleSink, BlobSource, Input } from './mediabunny.min.mjs';

self.onmessage = async ({ data: { file, rate, duration } }) => {
    const input = new Input({ source: new BlobSource(file), formats: ALL_FORMATS });
    try {
        const track = await input.getPrimaryAudioTrack();
        if (!track) throw new Error('No audio track in this video.');
        if (!await track.canDecode()) throw new Error('Audio codec unavailable in this browser.');
        const sink = new AudioSampleSink(track);
        const length = Math.ceil(duration * rate);
        let offset = 0;
        let peaks = [];
        let lastUpdate = performance.now();
        let plane = new Float32Array(0);

        function flush() {
            if (!peaks.length) return;
            postMessage({ offset, peaks });
            offset += peaks.length / 2;
            peaks = [];
            lastUpdate = performance.now();
        }

        for await (const sample of sink.samples()) {
            try {
                const { numberOfFrames, numberOfChannels, timestamp, sampleRate } = sample;
                if (plane.length < numberOfFrames) plane = new Float32Array(numberOfFrames);
                // Use presentation times so silence and delayed audio stay aligned with the video.
                const first = timestamp * rate;
                const step = rate / sampleRate;
                const end = Math.min(length, Math.ceil(first + numberOfFrames * step));
                while (offset + peaks.length / 2 < end) peaks.push(0, 0);
                for (let channel = 0; channel < numberOfChannels; channel++) {
                    sample.copyTo(plane, { planeIndex: channel, format: 'f32-planar' });
                    for (let i = 0; i < numberOfFrames; i++) {
                        const index = 2 * (Math.floor(first + i * step) - offset);
                        if (index < 0 || index >= peaks.length) continue;
                        peaks[index] = Math.min(peaks[index], plane[i]);
                        peaks[index + 1] = Math.max(peaks[index + 1], plane[i]);
                    }
                }
                if (performance.now() - lastUpdate > 150 && peaks.length > 2) {
                    // The last bucket may span two decoded samples.
                    const carry = peaks.splice(-2);
                    flush();
                    peaks = carry;
                }
            } finally {
                sample.close();
            }
        }
        flush();
        postMessage({ done: true });
    } catch (error) {
        postMessage({ error: error.message });
    } finally {
        input.dispose();
    }
};
