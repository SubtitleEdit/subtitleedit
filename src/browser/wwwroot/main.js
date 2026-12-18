import { initOffline } from './offline.js';
import { provideAudio } from './web-audio.js';
import { indexFrames, updateFrame } from './frames.js';
import { decode, formats, isSubtitle } from './files.js';
import { reviewing } from './cue.js';
import { dotnet } from './_framework/dotnet.js';

import { initEditor, editNewCue, followActive, setCaptions, updateCaption, historyChanged, pickRow, refresh, loadDocument, showName, canReplace, toolSelection } from './editor.js';
import { initTools } from './tools.js';
import { initSettings, settings } from './settings.js';
import { initTranscription, setSource } from './transcription.js';

const video = document.querySelector('video');
const fileInput = document.querySelector('#file');
const openButton = document.querySelector('#open');
const timeline = document.querySelector('#timeline');
const status = document.querySelector('#status');
const output = document.querySelector('output');
const rate = 128;
let app, worker, url, animation;
const pan = document.querySelector('#pan');
const zoomIn = document.querySelector('#in');
const zoomOut = document.querySelector('#out');
const fit = document.querySelector('#fit');
const subInput = document.querySelector('#subs');
const load = document.querySelector('#load');
const subrow = document.querySelector('#subrow');
const subname = document.querySelector('#subname');
let start = 0, span = 0, duration = 0;
let request = 0, dragging = false;

function viewport(left, width) {
    span = Math.min(duration, Math.max(1, width));
    start = Math.max(0, Math.min(duration - span, left));
    pan.hidden = span === duration;
    pan.max = duration - span;
    pan.value = start;
    pan.setAttribute('aria-valuetext', format(start));
    zoomIn.disabled = span <= 1;
    zoomOut.disabled = fit.disabled = pan.hidden;
    document.querySelector('#factor').textContent = (span ? +(duration / span).toFixed(1) : 1) + '×';
    app.Viewport(start, start + span);
}

function zoom(multiplier, fraction) {
    if (!duration) return;
    const width = Math.min(duration, Math.max(1, span * multiplier));
    if (fraction === undefined) {
        const time = video.currentTime;
        const center = time >= start && time <= start + span ? time : start + span / 2;
        viewport(center - width / 2, width);
    } else {
        viewport(start + fraction * (span - width), width);
    }
}

function clearSubtitles() {
    request++;
    loadDocument('', '');
    subrow.hidden = true;
}

async function recognize(file) {
    const dialog = document.querySelector('#ocr');
    const progress = document.querySelector('#ocrStatus');
    video.pause();
    progress.textContent = 'Reading subtitle images…';
    document.querySelector('#stopOcr').onclick = () => dialog.close();
    dialog.showModal();
    try {
        const bytes = new Uint8Array(await file.arrayBuffer());
        if (!dialog.open) return null;
        const count = app.StartOcr(bytes);
        let last = 0;
        for (let i = 0; i < count; i++) {
            if (performance.now() - last > 40) {
                progress.textContent = 'Recognizing image ' + (i + 1) + ' of ' + count;
                await new Promise(resolve => requestAnimationFrame(resolve));
                last = performance.now();
                if (!dialog.open) return null;
            }
            app.ReadPicture(i);
        }
        return app.FinishOcr(false);
    } finally {
        app.FinishOcr(true);
        dialog.close();
    }
}

async function openSubtitles(file) {
    if (!file) return;
    if (!isSubtitle(file)) {
        status.textContent = 'Choose a subtitle file such as .srt or .vtt. Use Open video for video files.';
        return;
    }
    if (!canReplace()) return;
    const current = ++request;
    subrow.hidden = false;
    subname.textContent = 'Reading subtitles…';
    try {
        const isSup = /\.sup$/i.test(file.name);
        const content = isSup ? await recognize(file) : await decode(file);
        if (request !== current) return;
        if (content === null) return showName();
        const count = loadDocument(file.name, content, isSup);
        if (!count) throw new Error('Empty subtitle');

    } catch (error) {
        if (request !== current) return;
        showName();
        status.textContent = 'Could not read subtitles. Check the file format and encoding.';
        console.warn(error);
    }
}

function format(seconds) {
    const ms = Math.round(seconds * 1000);
    const pad = n => String(n).padStart(2, '0');
    const hours = Math.floor(ms / 3600000);
    return (hours ? pad(hours) + ':' : '') + pad(Math.floor(ms / 60000) % 60) + ':' +
        pad(Math.floor(ms / 1000) % 60) + '.' + String(ms % 1000).padStart(3, '0');
}

function update() {
    cancelAnimationFrame(animation);
    if (!Number.isFinite(video.duration)) return;
    if (!reviewing() && settings.follow && !dragging) followActive();
    if (settings.follow && !dragging && span && (video.currentTime < start || video.currentTime > start + span)) {
        viewport(video.currentTime - span * 0.15, span);
    }
    app.Position(video.currentTime);
    updateFrame();
    output.value = format(video.currentTime) + ' / ' + format(video.duration);
    timeline.setAttribute('aria-valuenow', video.currentTime);
    if (!video.paused && !video.ended) animation = requestAnimationFrame(update);
}

function seek(seconds, fromList = false) {
    if (!Number.isFinite(video.duration)) return;
    if (fromList && duration) {
        const width = Math.min(span, 15);
        viewport(seconds - width * 0.2, width);
    }
    video.currentTime = Math.min(video.duration, Math.max(0, seconds));
    update();
}

function analyze(file) {
    const length = video.duration;
    if (!Number.isFinite(length) || length <= 0 || length > 86400) {
        status.textContent = 'Waveform requires a finite video of up to 24 hours.';
        return;
    }
    setSource(file);
    indexFrames(file, seek);
    document.querySelector('#back').disabled = document.querySelector('#forward').disabled =
        document.querySelector('#play').disabled = false;
    duration = length;
    app.Reset(duration, rate);
    viewport(0, duration);
    timeline.setAttribute('aria-valuemax', duration);
    update();
    status.textContent = 'Reading audio…';
    const job = worker = new Worker('./peaks.js', { type: 'module' });
    function finish(message) {
        job.terminate();
        if (worker === job) status.textContent = message;
    }
    job.onerror = () => finish('Could not load the audio decoder.');
    job.onmessage = ({ data }) => {
        if (worker !== job) return;
        if (data.webAudio) {
            status.textContent = 'Decoding with Web Audio…';
            return provideAudio(job, file, duration, data.channels, () => worker === job);
        }
        if (data.error) return finish(data.error);
        if (data.done) return finish('Waveform ready');
        app.Peaks(data.offset, data.peaks);
        const progress = (data.offset + data.peaks.length / 2) / (duration * rate);
        status.textContent = 'Building waveform · ' + Math.min(99, Math.floor(progress * 100)) + '%';
    };
    job.postMessage({ file, rate, duration });
}

function openFile(file) {
    if (!file || !app || (url && !canReplace())) return false;
    setSource(null);
    indexFrames(null, seek);
    document.querySelector('#back').disabled = document.querySelector('#forward').disabled =
        document.querySelector('#play').disabled = true;
    worker?.terminate();
    worker = null;
    video.pause();
    if (url) {
        URL.revokeObjectURL(url);
        clearSubtitles();
    }
    duration = 0;
    viewport(0, 0);
    app.Reset(0, rate);
    output.value = '00:00.000 / 00:00.000';
    timeline.setAttribute('aria-valuemax', 0);
    timeline.setAttribute('aria-valuenow', 0);
    document.querySelector('#name').textContent = file.name;
    document.querySelector('#empty').hidden = true;
    document.querySelector('#waveHint').hidden = true;
    video.hidden = false;
    status.textContent = 'Opening video…';
    video.onloadedmetadata = () => analyze(file);
    video.onerror = () => {
        worker?.terminate();
        worker = null;
        status.textContent = 'Video unavailable. Try an H.264 MP4.';
    };
    video.src = url = URL.createObjectURL(file);
    return true;
}

// Keep the time under the midpoint of a pinch fixed. Wait for pointer-up
// before seeking so putting a second finger down never moves the playhead.
function bindTimelineGestures() {
    const pointers = new Map();
    let gesture;
    const fraction = x => {
        const bounds = timeline.getBoundingClientRect();
        return (x - bounds.left) / bounds.width;
    };

    // Matches OriginalDragEdge in the shared desktop drag logic.
    const leftEdge = 0, rightEdge = 1, move = 2;
    const guide = document.querySelector('#edgeGuide');
    let hold;
    function targetAt(event) {
        const bounds = timeline.getBoundingClientRect();
        // Keep the ruler available for panning even when cues cover the entire view.
        if (!duration || event.shiftKey || bounds.bottom - event.clientY <= 20) return null;
        const tolerance = event.pointerType === 'touch' ? 14 : 7;
        const time = start + span * fraction(event.clientX);
        const [index, part] = app.DragTarget(time, tolerance * span / bounds.width);
        if (index < 0) return { create: true };
        const target = { index, part };
        if (part === move) return target;
        const { cues } = toolSelection();
        const first = part === rightEdge ? index : index - 1;
        const end = cues[first]?.cue.endTime;
        const begin = cues[first + 1]?.cue.startTime;
        const other = part === rightEdge ? begin : end;
        if (end <= begin && Math.abs(time - other) * bounds.width <= (event.altKey ? 100 : tolerance) * span) {
            target.boundary = first;
            target.linked = event.altKey;
        }
        return target;
    }
    function showEdge(target) {
        const { cues } = toolSelection();
        const cue = cues[target.index].cue;
        const left = target.part === leftEdge;
        const time = left ? cue.startTime : cue.endTime;
        const at = (time - start) / span;
        guide.style.left = Math.max(0, Math.min(1, at)) * 100 + '%';
        guide.classList.toggle('reverse', at > 0.5);
        guide.textContent = (target.linked ? 'Both' : left ? 'Start' : 'End') + ' ' + format(time);
        guide.hidden = false;
        if (dragging && settings.scrubEdges && video.currentTime !== time) video.currentTime = time;
    }
    function hover(event) {
        if (event.pointerType !== 'mouse') return;
        const target = targetAt(event);
        timeline.style.cursor = target?.create ? 'crosshair' : target ? (target.part === move ? 'grab' : 'ew-resize') :
            span < duration ? 'grab' : '';
    }
    function hideEdge() {
        clearTimeout(hold);
        guide.hidden = true;
        guide.textContent = '';
    }
    function finishDrag(cancel) {
        hideEdge();
        timeline.style.cursor = '';
        if (!dragging) return;
        dragging = false;
        if (gesture.target?.create) {
            if (cancel) app.CancelDraw();
            else if (app.DrawCue(gesture.anchor, gesture.pointer, duration, true)) {
                editNewCue(false);
                status.textContent = 'Subtitle added';
            }
            else status.textContent = 'Drag at least 100 ms within a free gap.';
            return;
        }
        app.FinishDrag(cancel);
        if (cancel && settings.scrubEdges && gesture.target.part !== move) video.currentTime = gesture.originalTime;
        refresh();
    }
    function cancelGesture() {
        finishDrag(true);
        pointers.clear();
    }
    window.addEventListener('blur', cancelGesture);
    timeline.addEventListener('keydown', event => {
        if (event.key === 'Escape') cancelGesture();
    });
    timeline.addEventListener('pointerdown', event => {
        if (!duration || event.button !== 0 || pointers.size >= 2) return;
        timeline.focus({ preventScroll: true });
        timeline.setPointerCapture(event.pointerId);
        pointers.set(event.pointerId, event.clientX);
        const [a, b] = pointers.values();
        if (b === undefined) {
            gesture = { x: a, left: start, anchor: start + span * fraction(a), tap: true, target: targetAt(event),
                threshold: event.pointerType === 'touch' ? 6 : 3 };
            const target = gesture.target;
            if (target?.boundary !== undefined && event.pointerType === 'touch') {
                hold = setTimeout(() => {
                    target.linked = true;
                    showEdge(target);
                }, 400);
            }
        } else {
            finishDrag(true);
            gesture = {
                distance: Math.max(1, Math.abs(b - a)),
                width: span,
                time: start + span * fraction((a + b) / 2)
            };
        }
    });
    timeline.addEventListener('pointermove', event => {
        if (!pointers.has(event.pointerId)) {
            hover(event);
            return;
        }
        pointers.set(event.pointerId, event.clientX);
        const [a, b] = pointers.values();
        if (b !== undefined) {
            const width = Math.min(duration, Math.max(1, gesture.width * gesture.distance / Math.max(1, Math.abs(b - a))));
            viewport(gesture.time - width * fraction((a + b) / 2), width);
        } else {
            const pixels = a - gesture.x;
            if (gesture.tap && Math.abs(pixels) < gesture.threshold) return;
            clearTimeout(hold);
            gesture.tap = false;
            const delta = pixels * span / timeline.getBoundingClientRect().width;
            if (gesture.target) {
                const target = gesture.target;
                if (!dragging) {
                    // Resolve a tight pair once, from the first intentional movement.
                    if (target.boundary !== undefined && !target.linked) {
                        target.index = pixels < 0 ? target.boundary : target.boundary + 1;
                        target.part = pixels < 0 ? rightEdge : leftEdge;
                    }
                    dragging = true;
                    gesture.originalTime = video.currentTime;
                    video.pause();
                    timeline.style.cursor = target.create ? 'crosshair' : target.part === move ? 'grabbing' : 'ew-resize';
                }
                if (gesture.target.create) {
                    gesture.pointer = Math.max(start, Math.min(start + span, gesture.anchor + delta));
                    app.DrawCue(gesture.anchor, gesture.pointer, duration, false);
                } else {
                    if (target.linked) app.DragBoundary(target.boundary, delta, duration);
                    else app.Drag(target.index, target.part, delta, duration);
                    if (target.part !== move) showEdge(target);
                }
            } else {
                timeline.style.cursor = 'grabbing';
                viewport(gesture.left - delta, span);
            }
        }
    });
    function finish(event) {
        if (!pointers.delete(event.pointerId)) return;
        hideEdge();
        if (dragging) {
            finishDrag(event.type !== 'pointerup');
        } else if (pointers.size) {
            gesture = { x: pointers.values().next().value, left: start, tap: false };
        } else if (gesture.tap && event.type === 'pointerup') {
            seek(start + span * fraction(event.clientX));
        }
        if (!pointers.size) {
            timeline.style.cursor = '';
            hover(event);
        }
    }
    timeline.addEventListener('pointercancel', finish);
    timeline.addEventListener('pointerup', finish);
    timeline.addEventListener('lostpointercapture', finish);
}

function ready() {
    initEditor(app, seek, viewport);
    initTools(app);
    initSettings(app, video, () => { refresh(); showName(); }, formats);
    initTranscription(video, (name, content) => canReplace() && loadDocument(name, content, true));
    const play = document.querySelector('#play');
    play.onclick = () => video.paused ? video.play() : video.pause();
    function updatePlay() {
        play.querySelector('span').textContent = video.paused ? 'Play' : 'Pause';
        play.setAttribute('aria-label', video.paused ? 'Play' : 'Pause');
        play.querySelector('path').setAttribute('d', video.paused ? 'M6 3l14 9-14 9Z' : 'M6 4h4v16H6zM14 4h4v16h-4z');
    }
    video.onplay = video.onpause = updatePlay;
    updatePlay();
    document.querySelector('#back').onclick = () => seek(video.currentTime - settings.step);
    document.querySelector('#forward').onclick = () => seek(video.currentTime + settings.step);
    const pickVideo = document.querySelector('#pickVideo');
    pickVideo.disabled = false;
    pickVideo.onclick = () => fileInput.click();
    load.disabled = openButton.disabled = false;
    initOffline();
    load.onclick = document.querySelector('#pickSubs').onclick = () => subInput.click();
    showName();
    subInput.onchange = () => {
        openSubtitles(subInput.files[0]);
        subInput.value = '';
    };
    document.querySelector('#remove').onclick = () => canReplace() && clearSubtitles();
    zoomIn.onclick = () => zoom(0.5);
    zoomOut.onclick = () => zoom(2);
    fit.onclick = () => viewport(0, duration);
    pan.oninput = () => viewport(Number(pan.value), span);
    timeline.addEventListener('wheel', event => {
        if (dragging || !duration) return;
        // Read deltaMode first so Firefox reports line and page deltas consistently.
        const { deltaMode, deltaX, deltaY } = event;
        const delta = Math.abs(deltaX) > Math.abs(deltaY) ? deltaX : deltaY;
        if (!delta) return;
        event.preventDefault();
        const bounds = timeline.getBoundingClientRect();
        if (event.ctrlKey || event.metaKey) {
            zoom(delta < 0 ? 0.8 : 1.25, (event.clientX - bounds.left) / bounds.width);
            return;
        }
        const unit = deltaMode === WheelEvent.DOM_DELTA_PAGE ? bounds.width :
            deltaMode === WheelEvent.DOM_DELTA_LINE ? 32 : 1;
        viewport(start + delta * unit * span / bounds.width, span);
    }, { passive: false });
    status.textContent = 'Choose a video to begin';
    openButton.onclick = () => fileInput.click();
    fileInput.onchange = () => {
        openFile(fileInput.files[0]);
        fileInput.value = '';
    };
    for (const event of ['playing', 'pause', 'seeked', 'ended']) video.addEventListener(event, update);
    bindTimelineGestures();
    timeline.addEventListener('keydown', event => {
        if (event.key === '+' || event.key === '=' || event.key === '-') {
            event.preventDefault();
            zoom(event.key === '-' ? 2 : 0.5);
        }
        if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') {
            event.preventDefault();
            seek(video.currentTime + (event.key === 'ArrowRight' ? settings.step : -settings.step));
        }
    });
}

window.ondragover = event => event.preventDefault();
window.ondrop = event => {
    event.preventDefault();
    if (openButton.disabled) return;
    const files = Array.from(event.dataTransfer.files);
    const media = files.find(file => !isSubtitle(file));
    if (media && !openFile(media)) return;
    openSubtitles(files.find(isSubtitle));
};

try {
    const runtime = await dotnet.create();
    runtime.setModuleImports('media', { ready, setCaptions, updateCaption, historyChanged, pickRow });
    const assembly = runtime.getConfig().mainAssemblyName;
    app = (await runtime.getAssemblyExports(assembly)).App;
    await runtime.runMain(assembly, []);
} catch (error) {
    status.textContent = 'Could not start Avalonia. See browser console for details.';
    console.error(error);
}
