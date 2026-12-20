import { initFiles, formats, defaultFormatIndex } from './files.js';
import { initDrafts } from './drafts.js';
import { initBrowse } from './browse.js';
import { initCueCommands, stopReview } from './cue.js';
const el = id => document.getElementById(id);
const text = el('text');
const video = document.querySelector("video");
let app, seek, track, cues = [], selected = -1, warnings = [], previousActive = -1;
let sourceName = '';
const sourceFormat = () => sourceName ? app.SourceFormat() : defaultFormatIndex();
const documentName = () => sourceName || 'subtitles' + formats[defaultFormatIndex()].ext;
let revision = 0, saved = 0, drafts, captions = true;
const pendingText = () => document.activeElement === text && cues[selected] && text.value.trim() && text.value.trim() !== cues[selected].value;
const dirty = () => revision !== saved || pendingText();

let cjkFont;
function ensureFont(value) {
    if (cjkFont || !/[\p{Script=Han}\p{Script=Bopomofo}\p{Script=Hiragana}\p{Script=Katakana}\p{Script=Hangul}\u3000-\u303f\uff01-\uff60]/u.test(value)) return;
    cjkFont = fetch('./NotoSansCJKtc-Regular.otf')
        .then(response => {
            if (!response.ok) throw new Error('Font download failed: ' + response.status);
            return response.arrayBuffer();
        })
        .then(bytes => app.InstallCjkFont(new Uint8Array(bytes)))
        .catch(error => {
            cjkFont = null;
            console.warn(error);
            el('status').textContent = 'Could not load the CJK font. Check your connection and reopen the subtitles.';
        });
}

function escapeCue(value) {
    ensureFont(value);
    return value.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;');
}

export function setCaptions(times, texts) {
    stopReview();
    track ??= video.addTextTrack('subtitles', 'Subtitle Edit');
    track.mode = 'hidden';
    for (const { cue } of cues) track.removeCue(cue);
    cues = texts.map((value, i) => {
        const cue = new VTTCue(times[i * 2], times[i * 2 + 1], escapeCue(value));
        cue.id = String(i);
        track.addCue(cue);
        return { cue, value };
    });
    track.mode = cues.length ? (captions ? 'showing' : 'hidden') : 'disabled';
    selected = previousActive = -1;
    for (const id of ['save', 'tools', 'saveAs', 'statistics', 'browse', 'toggleCaptions']) el(id).disabled = !cues.length;
    showName();
}

export function showName() {
    el('untitled').textContent = 'Untitled' + formats[defaultFormatIndex()].ext;
    el('sourceFormat').textContent = formats[sourceFormat()].label;
    el('startList').hidden = !!cues.length;
    el('subrow').hidden = !cues.length;
    el('subname').textContent = documentName() + ' · ' + cues.length + (cues.length === 1 ? ' cue' : ' cues') + (dirty() ? ' *' : '');
}

export function updateCaption(index, start, end, value) {
    const item = cues[index];
    item.cue.startTime = start;
    item.cue.endTime = end;
    item.cue.text = escapeCue(value);
    item.value = value;
    selected = index;
    showEditor();
}

export function followActive() {
    const cue = track?.activeCues?.[0];
    const active = cue && cue.startTime <= video.currentTime && video.currentTime < cue.endTime ? Number(cue.id) : -1;
    if (active !== previousActive && active >= 0 && !document.activeElement.matches('#editor input, #text')) select(active);
    previousActive = active;
}

function clock(seconds) {
    const ms = Math.round(seconds * 1000);
    return String(Math.floor(ms / 3600000)).padStart(2, '0') + ':' +
        String(Math.floor(ms / 60000) % 60).padStart(2, '0') + ':' +
        String(Math.floor(ms / 1000) % 60).padStart(2, '0') + '.' + String(ms % 1000).padStart(3, '0');
}

function counts() {
    const lines = text.value.split('\n').map(line => [...line].length);
    el('length').textContent = 'Line length ' + lines.join(' / ');
    el('count').textContent = 'Total ' + lines.reduce((sum, n) => sum + n, 0);
}

function editTiming() {
    const time = /^(\d{1,2}):([0-5]\d):([0-5]\d)(?:[.,](\d{1,3}))?$/.exec(el('showTime').value.trim());
    const duration = Math.round(Number(el('duration').value.replace(',', '.')) * 1000);
    const start = time && (+time[1] * 3600 + +time[2] * 60 + +time[3]) * 1000 + Number((time[4] || '').padEnd(3, '0'));
    const ok = time && duration >= 100 && duration <= 86400000 && app.EditTiming(selected, start, duration);
    showEditor();
    if (!ok) el('warning').textContent = 'Check time, duration and gap.';
}

function showEditor() {
    const item = cues[selected];
    el('cueActions').disabled = !item;
    el('previous').disabled = selected <= 0;
    el('next').disabled = selected + 1 >= cues.length;
    el('showTime').disabled = el('duration').disabled = !item;
    el('showTime').value = item ? clock(item.cue.startTime) : '';
    el('duration').value = item ? (item.cue.endTime - item.cue.startTime).toFixed(3) : '';
    text.disabled = el('delete').disabled = el('splitCue').disabled = !item;
    el('mergePrevious').disabled = selected <= 0;
    el('merge').disabled = !item || selected + 1 >= cues.length;
    el('current').textContent = item ? '#' + (selected + 1) + '  ' + clock(item.cue.startTime) + ' – ' + clock(item.cue.endTime) : 'No cue selected';
    if (text.value !== (item?.value ?? '')) text.value = item?.value ?? '';
    counts();
    el('warning').textContent = warnings[selected] || '';
}

function select(index) {
    selected = index;
    app.SelectRow(index);
    showEditor();
    el('metrics').textContent = app.Report(index, text.value);
}

export function toolSelection() {
    return { number: selected + 1, cues };
}

export function pickRow(index) {
    queueMicrotask(() => {
        if (!cues[index]) return;
        video.pause();
        select(index);
        seek(cues[index].cue.startTime, true);
    });
}

export function refresh() {
    warnings = app.CheckRules();
    const count = warnings.filter(Boolean).length;
    el('issues').textContent = count ? count + (count === 1 ? ' issue' : ' issues') : 'No issues';
    el('issues').disabled = !count;
    select(selected);
}

export function historyChanged(canUndo, canRedo, index, current) {
    el('undo').disabled = !canUndo;
    el('redo').disabled = !canRedo;
    revision = current;
    selected = index;
    showName();
    drafts.schedule();
    queueMicrotask(refresh);
}

export function canReplace() {
    return !dirty() || confirm('Discard changes to the current subtitles?');
}

export function loadDocument(fileName, content, generated = false) {
    drafts.flush();
    const count = app.LoadSubtitles(generated ? 'generated.srt' : fileName, content);
    if (!count && fileName) return 0;
    drafts.reset();
    if (generated) drafts.schedule();
    sourceName = fileName;
    saved = generated ? -1 : 0;
    showName();
    return count;
}

function layout(view) {
    el('workspace').dataset.layout = view;
    try { localStorage.setItem('subtitleEdit.browser.layout', view); } catch { /* Session only. */ }
    for (const button of document.querySelectorAll('[data-view]'))
        button.setAttribute('aria-pressed', button.dataset.view === view);
}

export function editNewCue(center) {
    if (el('workspace').dataset.layout === 'video') layout('split');
    select(selected);
    seek(cues[selected].cue.startTime, center);
    text.focus();
    text.select();
}

export function initEditor(api, seekVideo, viewport) {
    app = api;
    seek = seekVideo;
    initFiles(app, documentName, sourceFormat, () => {
        // The iPad share sheet can finish after a later edit or document change.
        const exportedCues = cues;
        const exportedRevision = revision;
        return () => {
            if (cues !== exportedCues || revision !== exportedRevision) return;
            drafts.flush();
            saved = revision;
            showName();
        };
    });
    drafts = initDrafts(() => {
        if (!cues.length) return null;
        const sources = app.DraftSources();
        if (pendingText()) sources[selected] = text.value.trim();
        const times = cues.flatMap(({ cue }) => [Math.round(cue.startTime * 1000), Math.round(cue.endTime * 1000)]);
        return { name: documentName(), format: formats[sourceFormat()].label, selected, sources, times, bookmarks: Array.from(app.Bookmarks()) };
    }, data => {
        if (!canReplace()) return false;
        drafts.flush();
        video.pause();
        const format = Math.max(0, formats.findIndex(f => f.label === data.format));
        if (!app.RestoreDraft(data.times, data.sources, format, Array.isArray(data.bookmarks) ? data.bookmarks : [])) throw new Error('Empty draft');
        drafts.reset();
        saved = -1;
        sourceName = data.name;
        selected = Math.min(cues.length - 1, Math.max(0, data.selected));
        showName();
        if (el('workspace').dataset.layout === 'video') layout('split');
        pickRow(selected);
        return true;
    });
    initBrowse(() => ({ cues, warnings, marks: new Set(app.Bookmarks()) }), index => {
        if (el('workspace').dataset.layout === 'video') layout('split');
        pickRow(index);
    });
    el('fileActions').disabled = el('add').disabled = false;
    el('newDocument').onclick = () => {
        el('fileMenu').hidePopover();
        if (!canReplace()) return;
        video.pause();
        loadDocument('', '');
        el('add').click();
    };
    el('toggleCaptions').onclick = () => {
        el('fileMenu').hidePopover();
        captions = !captions;
        track.mode = captions ? 'showing' : 'hidden';
        el('toggleCaptions').textContent = captions ? 'Hide video captions' : 'Show video captions';
    };
    el('swapPanes').onclick = () => {
        el('fileMenu').hidePopover();
        layout('split');
        const swapped = el('workspace').classList.toggle('swapped');
        try { localStorage.setItem('subtitleEdit.browser.swapped', String(swapped)); } catch { /* Session only. */ }
    };
    for (const id of ['insertBefore', 'insertAfter']) el(id).onclick = () => {
        el('cueMenu').hidePopover();
        video.pause();
        if (app.InsertAdjacent(selected, id === 'insertBefore', Number.isFinite(video.duration) ? video.duration : 86400))
            editNewCue(true);
        else el('status').textContent = 'There is no space on this side of the cue.';
    };
    el('cueMenu').addEventListener('beforetoggle', event => {
        if (event.newState !== 'open') return;
        const marks = app.Bookmarks();
        el('bookmark').textContent = marks.includes(selected) ? 'Remove bookmark' : 'Add bookmark';
        el('previousMark').disabled = el('nextMark').disabled = marks.length === 0;
    });
    function markAction(id) {
        el('cueMenu').hidePopover();
        if (id === 'bookmark') return app.ToggleBookmark(selected);
        const marks = app.Bookmarks();
        if (!marks.length) return;
        if (id === 'previousMark') marks.reverse();
        pickRow(marks.find(i => id === 'previousMark' ? i < selected : i > selected) ?? marks[0]);
    }
    for (const id of ['bookmark', 'previousMark', 'nextMark']) el(id).onclick = () => markAction(id);
    document.addEventListener('keydown', event => {
        if (event.key !== 'F2' || document.querySelector('dialog[open]')) return;
        event.preventDefault();
        text.blur();
        markAction(event.ctrlKey || event.metaKey ? 'bookmark' : event.shiftKey ? 'previousMark' : 'nextMark');
    });
    el('duplicate').onclick = () => {
        el('cueMenu').hidePopover();
        video.pause();
        if (app.Duplicate(selected, Number.isFinite(video.duration) ? video.duration : 86400)) editNewCue(true);
        else el('status').textContent = 'No room to duplicate this cue.';
    };
    el('mergePrevious').onclick = () => {
        el('cueMenu').hidePopover();
        video.pause();
        app.MergeNext(selected - 1);
    };
    initCueCommands(app, () => ({ index: selected, cue: cues[selected]?.cue, count: cues.length }), pickRow, viewport);
    try {
        el('workspace').classList.toggle('swapped', localStorage.getItem('subtitleEdit.browser.swapped') === 'true');
        const view = localStorage.getItem('subtitleEdit.browser.layout');
        if (['video', 'list', 'split'].includes(view)) layout(view);
    } catch { /* Storage unavailable. */ }
    for (const button of document.querySelectorAll('[data-view]')) button.onclick = () => layout(button.dataset.view);
    function jumpIssue(direction) {
        for (let i = 1; i <= cues.length; i++) {
            const index = (selected + direction * i + cues.length) % cues.length;
            if (warnings[index]) { pickRow(index); break; }
        }
        if (el('workspace').dataset.layout === 'video') layout('split');
    }
    el('issues').onclick = event => jumpIssue(event.shiftKey ? -1 : 1);
    document.addEventListener('keydown', event => {
        if (event.key !== 'F8' || el('issues').disabled || document.querySelector('dialog[open]')) return;
        event.preventDefault();
        text.blur();
        jumpIssue(event.shiftKey ? -1 : 1);
    });
    el('previous').onclick = () => pickRow(selected - 1);
    el('next').onclick = () => pickRow(selected + 1);
    text.oninput = () => {
        counts();
        el('metrics').textContent = app.Report(selected, text.value);
        drafts.schedule();
        showName();
    };
    // The iPad keyboard may cover the editor without resizing the layout viewport.
    window.visualViewport?.addEventListener('resize', () => {
        const field = document.activeElement;
        if (field.matches('#editor input, #text') && window.visualViewport.height < innerHeight * 0.8)
            field.scrollIntoView({ block: 'center' });
    });
    for (const field of [el('showTime'), el('duration')]) {
        field.onfocus = () => { video.pause(); field.select(); };
        field.onchange = editTiming;
        field.onkeydown = event => {
            if (event.key === 'Escape') showEditor();
            if (event.key === 'Enter' || event.key === 'Escape') field.blur();
        };
    }
    text.onfocus = () => video.pause();
    text.onchange = () => {
        if (selected < 0) return;
        app.EditText(selected, text.value);
        select(selected);
        showName();
    };
    text.onkeydown = event => {
        if (event.key === 'Escape') { select(selected); text.blur(); drafts.schedule(); showName(); }
        if (event.key === 'Enter' && event.altKey) {
            event.preventDefault();
            text.blur();
            if (selected + 1 < cues.length) { select(selected + 1); editNewCue(true); }
            else if (app.AddCue(cues[selected].cue.endTime, Number.isFinite(video.duration) ? video.duration : 86400))
                editNewCue(true);
            else el('status').textContent = 'No space after the last cue.';
        }
        if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) text.blur();
    };
    el('add').onclick = () => {
        video.pause();
        const media = Number.isFinite(video.duration);
        const start = media ? video.currentTime : cues[selected]?.cue.endTime ?? 0;
        if (!app.AddCue(start, media ? video.duration : 86400)) {
            el('status').textContent = 'No space here. Seek to a gap first.';
            return;
        }
        editNewCue(true);
    };
    el('splitCue').onclick = () => {
        video.pause();
        if (!app.SplitCue(selected, text.selectionStart, video.currentTime))
            el('warning').textContent = 'Choose a text split point with enough time on both sides.';
    };
    el('merge').onclick = () => { video.pause(); app.MergeNext(selected); };
    el('delete').onclick = () => app.DeleteCue(selected);
    el('undo').onclick = () => app.History(false);
    el('redo').onclick = () => app.History(true);
    document.addEventListener('keydown', event => {
        if (event.target.matches('input,textarea') || document.querySelector('dialog[open]')) return;
        if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'z') {
            event.preventDefault();
            app.History(event.shiftKey);
        }
    });
    window.addEventListener('beforeunload', event => {
        drafts.flush();
        if (dirty()) { event.preventDefault(); event.returnValue = true; }
    });
}
