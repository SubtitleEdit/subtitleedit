// Web Audio is window-only. Share in-flight decoding when speech starts during analysis.
const pending = new WeakMap();

async function decode(file, duration, channels) {
    // decodeAudioData needs the entire file and returns all PCM at once. Bound both
    // allocations on tablets. These limits do not apply to streaming WebCodecs.
    const rate = 16000;
    if (file.size > 128 * 1024 * 1024 || duration * channels * rate * 4 > 64 * 1024 * 1024) {
        throw new Error('Too large for Web Audio. Try a shorter clip or a browser with WebCodecs audio support.');
    }
    const context = new OfflineAudioContext(1, 1, rate);
    return context.decodeAudioData(await file.arrayBuffer());
}

export async function provideAudio(job, file, duration, channels, isCurrent) {
    try {
        let decoding = pending.get(file);
        if (!decoding) {
            decoding = decode(file, duration, channels).finally(() => pending.delete(file));
            pending.set(file, decoding);
        }
        const buffer = await decoding;
        if (!isCurrent()) return;
        const { numberOfChannels, sampleRate, length } = buffer;
        const data = new Float32Array(length * numberOfChannels);
        for (let i = 0; i < numberOfChannels; i++) {
            buffer.copyFromChannel(data.subarray(i * length, (i + 1) * length), i);
        }
        job.postMessage({ data, numberOfChannels, sampleRate }, [data.buffer]);
    } catch (error) {
        if (isCurrent()) job.postMessage({ error: error.message || 'Web Audio could not decode this file.' });
    }
}
