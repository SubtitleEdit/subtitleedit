import { ALL_FORMATS, BlobSource, EncodedPacketSink, Input } from './mediabunny.min.mjs';

self.onmessage = async ({ data: { file, duration } }) => {
    const input = new Input({ source: new BlobSource(file), formats: ALL_FORMATS });
    try {
        const track = await input.getPrimaryVideoTrack();
        if (!track) throw new Error('No video track');
        const sink = new EncodedPacketSink(track);
        const frames = [], keys = [];
        for await (const packet of sink.packets(undefined, undefined, { metadataOnly: true })) {
            if (packet.timestamp < 0 || packet.timestamp >= duration) continue;
            frames.push(packet.timestamp);
            if (packet.type === 'key') keys.push(packet.timestamp);
        }
        // B-frames arrive in decode order. Navigation always uses presentation order.
        function sorted(values) {
            const times = Float64Array.from(values).sort();
            let count = 0;
            for (const t of times) if (!count || t > times[count - 1]) times[count++] = t;
            return times.subarray(0, count);
        }
        if (!frames.length) throw new Error('No frame timestamps');
        const times = sorted(frames), keyframes = sorted(keys);
        postMessage({ times, keyframes }, [times.buffer, keyframes.buffer]);
    } catch (error) {
        postMessage({ error: error.message });
    } finally { input.dispose(); }
};
