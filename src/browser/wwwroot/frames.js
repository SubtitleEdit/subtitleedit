import { settings } from './settings.js';

const el = id => document.getElementById(id);
const video = document.querySelector('video');
let times, keys, worker, seek;

// Return the last presentation timestamp at or before the playhead.
function indexAt(list, seconds) {
    let lo = 0, hi = list.length;
    while (lo < hi) {
        const mid = Math.floor((lo + hi) / 2);
        if (list[mid] <= seconds + 0.000001) lo = mid + 1;
        else hi = mid;
    }
    return lo - 1;
}

export function updateFrame() {
    if (!times) return;
    el('frameNumber').textContent = 'Frame ' + (Math.max(0, indexAt(times, video.currentTime)) + 1) +
        ' / ' + times.length;
}

export function indexFrames(file, seekVideo) {
    worker?.terminate();
    times = keys = null;
    seek = seekVideo;
    el('frameNumber').textContent = file ? 'Indexing frames…' : '';
    for (const id of ['frameBack', 'frameNext', 'keyBack', 'keyNext', 'gotoPosition']) el(id).disabled = true;
    if (!file) return;
    el('gotoPosition').disabled = false;
    const job = worker = new Worker('./frame-index.js', { type: 'module' });
    function finish(data) {
        if (job !== worker) return;
        job.terminate();
        worker = null;
        times = data?.times;
        keys = data?.keyframes;
        for (const id of ['frameBack', 'frameNext']) el(id).disabled = false;
        for (const id of ['keyBack', 'keyNext']) el(id).disabled = !keys?.length;
        updateFrame();
        if (!times) el('frameNumber').textContent = 'Estimated frames';
    }
    job.onmessage = event => finish(event.data);
    job.onerror = () => finish(null);
    job.postMessage({ file, duration: video.duration });
}

function go(time) {
    video.pause();
    seek(time);
}

function step(direction, key) {
    const list = key ? keys : times;
    if (!list?.length) {
        if (!key) go(video.currentTime + direction / settings.fps);
        return;
    }
    const current = indexAt(list, video.currentTime);
    const betweenKeys = key && current >= 0 && video.currentTime - list[current] > 0.0001;
    const target = direction < 0 && (betweenKeys || video.ended) ? current : current + direction;
    // Seek just inside the frame to avoid rounding down at fractional time bases.
    go(list[Math.max(0, Math.min(target, list.length - 1))] + 0.00001);
}

for (const [id, delta, key] of [['frameBack', -1, false], ['frameNext', 1, false],
    ['keyBack', -1, true], ['keyNext', 1, true]]) {
    el(id).onclick = () => { el('fileMenu').hidePopover(); step(delta, key); };
}
document.addEventListener('keydown', event => {
    if (event.ctrlKey || event.altKey || event.metaKey || event.target.matches('input,textarea,select') ||
        document.querySelector('dialog[open], :popover-open')) return;
    if (event.code !== 'Comma' && event.code !== 'Period') return;
    if (el(event.shiftKey ? 'keyNext' : 'frameNext').disabled) return;
    event.preventDefault();
    step(event.code === 'Comma' ? -1 : 1, event.shiftKey);
});

el('gotoPosition').onclick = () => {
    el('fileMenu').hidePopover();
    video.pause();
    el('positionInput').value = video.currentTime.toFixed(3);
    el('positionInput').max = video.duration;
    el('positionFrame').disabled = !times;
    el('positionFrame').max = times?.length || 1;
    el('positionFrame').value = times ? Math.max(1, indexAt(times, video.currentTime) + 1) : '';
    el('positionDialog').showModal();
};
el('positionInput').oninput = () => {
    if (times) el('positionFrame').value = Math.max(1, indexAt(times, el('positionInput').valueAsNumber) + 1);
};
el('positionFrame').oninput = () => {
    if (times && el('positionFrame').checkValidity())
        el('positionInput').value = times[el('positionFrame').valueAsNumber - 1] + 0.00001;
};
el('positionForm').onsubmit = event => {
    event.preventDefault();
    el('positionDialog').close();
    go(el('positionInput').valueAsNumber);
};
el('closePosition').onclick = () => el('positionDialog').close();

// Shift by the local frame interval, keeping the subtitle duration unchanged.
export function frameOffset(seconds, direction) {
    if (!times) return Math.round(direction * 1000 / settings.fps);
    const i = Math.max(0, indexAt(times, seconds + 0.0005));
    const other = times[i + direction];
    return other === undefined ? 0 : Math.round(other * 1000) - Math.round(times[i] * 1000);
}
