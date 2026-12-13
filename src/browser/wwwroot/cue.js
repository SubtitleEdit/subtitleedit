import { frameOffset } from './frames.js';
const el = id => document.getElementById(id);
const video = document.querySelector('video');
let review = null;

export function stopReview() {
    review = null;
    el('loopCue').querySelector('span').textContent = 'Loop cue';
    el('cueActions').textContent = 'Cue ⌄';
}

// Called by the video clock before automatic row selection.
export function reviewing() {
    if (!review) return false;
    if (video.currentTime >= review.end) {
        if (review.loop) {
            const restart = video.ended;
            video.currentTime = review.start;
            if (restart) video.play().catch(stopReview);
        } else {
            const end = review.end;
            stopReview();
            video.pause();
            video.currentTime = Math.max(0, end - 0.001);
        }
    }
    return true;
}

export function initCueCommands(app, current, pickRow, viewport) {
    const menu = el('cueMenu');
    const mediaCommands = ['playCue', 'loopCue', 'zoomCue', 'setStart', 'setEnd', 'previewEnd', 'previewContext', 'seekStart', 'seekEnd', 'frameEarlier', 'frameLater'];
    menu.addEventListener('beforetoggle', event => {
        if (event.newState !== 'open') return;
        const { index, count } = current();
        el('cueNumber').value = index + 1;
        el('cueNumber').max = count;
        for (const id of mediaCommands) el(id).disabled = !Number.isFinite(video.duration);
    });
    el('jump').onsubmit = event => {
        event.preventDefault();
        menu.hidePopover();
        pickRow(el('cueNumber').valueAsNumber - 1);
    };

    function command(id) {
        menu.hidePopover();
        const { index, cue } = current();
        if (!cue || (mediaCommands.includes(id) && !Number.isFinite(video.duration))) return;
        let start = cue.startTime, end = cue.endTime;
        if (id === 'previewEnd') start = Math.max(start, Math.min(end, video.duration) - 1);
        if (id === 'previewContext') { start = Math.max(0, start - 1); end += 1; }
        const wasLooping = review?.loop;
        video.pause();
        stopReview();
        if (id === 'seekStart' || id === 'seekEnd') {
            video.currentTime = id === 'seekStart' ? start : end;
            return;
        }
        if (['playCue', 'loopCue', 'previewEnd', 'previewContext'].includes(id)) {
            if (id === 'loopCue' && wasLooping) return;
            if (start >= video.duration) {
                el('status').textContent = 'This cue starts after the video ends.';
                return;
            }
            video.currentTime = start;
            review = { start, end: Math.min(end, video.duration), loop: id === 'loopCue' };
            if (review.loop) {
                el('loopCue').querySelector('span').textContent = 'Stop loop';
                el('cueActions').textContent = 'Looping ⌄';
            }
            video.play().catch(() => { stopReview(); el('status').textContent = 'Unable to play this cue.'; });
            return;
        }
        if (id === 'zoomCue') {
            const width = Math.max(1, (end - start) * 1.5);
            video.currentTime = start;
            viewport((start + end - width) / 2, width);
            return;
        }
        const offset = id === 'frameEarlier' ? frameOffset(start, -1) :
            id === 'frameLater' ? frameOffset(start, 1) : id === 'earlier' ? -100 : id === 'later' ? 100 : 0;
        const from = Math.round((id === 'setStart' ? video.currentTime : start) * 1000) + offset;
        const to = Math.round((id === 'setEnd' ? video.currentTime : end) * 1000) + offset;
        if ((Number.isFinite(video.duration) && to > Math.round(video.duration * 1000) && to > Math.round(end * 1000)) ||
            !app.EditTiming(index, from, to - from)) {
            el('status').textContent = 'Cannot change timing. Check duration, gaps and video boundaries.';
        }
    }
    for (const id of [...mediaCommands, 'earlier', 'later']) el(id).onclick = () => command(id);
    video.addEventListener('pause', () => { if (video.paused && !video.ended && review) stopReview(); });
    video.addEventListener('seeking', () => {
        if (review && (video.currentTime < review.start || video.currentTime >= review.end)) stopReview();
    });
    const keys = { p: 'playCue', l: 'loopCue', z: 'zoomCue', '[': 'setStart', ']': 'setEnd' };
    document.addEventListener('keydown', event => {
        if (event.ctrlKey || event.metaKey || event.altKey || event.repeat ||
            event.target.matches('input,textarea,select,video') || document.querySelector('dialog[open], :popover-open')) return;
        const id = keys[event.key.toLowerCase()];
        if (id) command(id);
        else if (event.code === 'Space' && !event.target.closest('button')) el('play').click();
        else return;
        event.preventDefault();
    });
}
