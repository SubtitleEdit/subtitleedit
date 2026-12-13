import { toolSelection } from './editor.js';
import { settings } from './settings.js';

export function initTools(app) {
    const el = id => document.getElementById(id);
    const dialog = el('batch');
    let mode;
    const menu = el('toolMenu');
    for (const [popup, button] of [[el('fileMenu'), el('fileActions')], [menu, el('tools')], [el('cueMenu'), el('cueActions')]]) {
        popup.addEventListener('beforetoggle', event => {
            if (event.newState !== 'open') return;
            const rect = button.getBoundingClientRect();
            const width = popup === el('fileMenu') ? 236 : Math.min(innerWidth * .96, innerWidth <= 550 ? innerWidth : 484);
            popup.style.left = Math.max(6, Math.min(rect.left, innerWidth - width - 8)) + 'px';
            popup.style.top = rect.bottom + 5 + 'px';
            popup.style.maxHeight = Math.max(100, innerHeight - rect.bottom - 15) + 'px';
            popup.scrollTop = 0;
        });
    }
    const hints = {
        sync: 'Use two different cues. Times are entered in seconds.',
        minimumGap: 'Shorten earlier cues to make room. Cues that would fall below 100 ms are skipped.',
        limits: 'Use the minimum and maximum durations from Rules. Extensions stop at the required gap.',
        bridge: 'Extend cue ends to close small gaps while keeping the minimum gap from Rules.',
        duplicates: 'Combine adjacent cues with identical text and formatting, including overlaps.',
        descriptions: 'Remove text in square brackets, including descriptions. Empty cues will be deleted.'
    };
    const merges = ['shortLines', 'continuations', 'sameTime'];
    let changes = [];
    let shown = 0;

    function displayMore() {
        const limit = Math.min(changes.length, shown + 150);
        while (shown < limit) {
            const row = document.createElement('li');
            for (const tag of ['strong', 'del', 'ins']) {
                const part = document.createElement(tag);
                part.textContent = changes[shown++];
                row.append(part);
            }
            el('changes').append(row);
        }
        el('more').hidden = shown === changes.length;
    }

    function setRange() {
        const { number, cues } = toolSelection();
        const scope = el('scope').value;
        const first = scope === 'all' ? 1 : scope === 'range' ? el('rangeFirst').valueAsNumber : number;
        const last = scope === 'current' ? number : scope === 'range' ? el('rangeLast').valueAsNumber : cues.length;
        if (!Number.isInteger(first) || !Number.isInteger(last) || first < 1 || last > cues.length || first > last)
            throw new Error('Choose a valid range from 1 to ' + cues.length + '.');
        app.SetToolRange(first, last);
        if (mode === 'unicode') {
            const counts = new Map();
            for (const { value } of cues.slice(first - 1, last)) {
                for (const char of value) if (char.codePointAt(0) > 255) counts.set(char, (counts.get(char) || 0) + 1);
            }
            const list = el('symbol');
            list.replaceChildren();
            for (const [char, n] of counts) {
                const code = char.codePointAt(0).toString(16).toUpperCase().padStart(4, '0');
                list.add(new Option(char + ' · U+' + code + ' × ' + n, char));
            }
        }
        if (mode === 'sync') {
            el('syncFirst').value = cues[first - 1].cue.startTime;
            el('syncLast').value = cues[last - 1].cue.startTime;
        }
        if (mode === 'spell') {
            const unknown = el('unknown');
            unknown.replaceChildren();
            for (const word of app.Spelling()) unknown.add(new Option(word, word));
            chooseWord();
        }
    }

    function durationFields() {
        const method = el('durationMethod').value;
        const input = el('durationValue');
        input.parentElement.hidden = method === 'reading';
        el('durationUnit').textContent = method === 'percent' ? 'Percentage' : 'Milliseconds';
        input.min = method === 'offset' ? -600000 : method === 'percent' ? 1 : 100;
        input.max = method === 'percent' ? 1000 : 600000;
        input.value = method === 'fixed' ? 2000 : method === 'percent' ? 110 : 100;
    }

    function preview(event) {
        el('applyBatch').disabled = true;
        el('changes').replaceChildren();
        el('more').hidden = true;
        shown = 0;
        try {
            if (!event || el('rangeControls').contains(event.target)) {
                for (const id of ['rangeFirst', 'rangeLast']) el(id).parentElement.hidden = el('scope').value !== 'range';
                setRange();
            }
            if (el('scope').value === 'range' && (!el('rangeFirst').checkValidity() || !el('rangeLast').checkValidity() ||
                +el('rangeFirst').value > +el('rangeLast').value)) throw new Error('Check the cue range.');
            if (merges.includes(mode)) {
                if (!el('mergeGap').checkValidity() || (mode !== 'sameTime' && !el('mergeLength').checkValidity()))
                    throw new Error('Check the gap and length.');
                changes = app.PreviewMerge(mode, el('mergeGap').valueAsNumber, el('mergeLength').valueAsNumber);
            } else if (mode === 'formatting') {
                el('colorLabel').hidden = el('formatTo').selectedIndex !== 3;
                changes = app.PreviewFormatting(el('formatFrom').selectedIndex, el('formatTo').selectedIndex, el('formatColor').value);
            } else if (mode === 'unicode') {
                if (!el('symbol').value) throw new Error('No matching characters in this range.');
                changes = app.PreviewReplace(el('symbol').value, el('symbolReplacement').value, true, false);
            } else if (mode === 'durations') {
                if (event?.target === el('durationMethod')) durationFields();
                if (!el('durationValue').checkValidity()) throw new Error('Check the duration value.');
                changes = app.PreviewDurations(el('durationMethod').value, el('durationValue').valueAsNumber);
            } else if (mode === 'find' || mode === 'spell') {
                if (!el('query').value) {
                    el('summary').textContent = mode === 'spell' ? 'No unknown words.' : 'Enter a search term.';
                    return;
                }
                changes = app.PreviewReplace(el('query').value, el('replacement').value, el('match').checked, el('whole').checked);
            } else if (mode === 'adjust') {
                if (!el('offset').checkValidity()) throw new Error('Enter a shift between 0.001 and 86400 seconds.');
                changes = app.PreviewShift(Math.round(el('offset').valueAsNumber * 1000) * Number(el('direction').value));
            } else if (mode === 'convert') {
                if (!el('fromFps').checkValidity() || !el('toFps').checkValidity())
                    throw new Error('Enter frame rates between 1 and 240.');
                changes = app.PreviewConversion(el('fromFps').valueAsNumber, el('toFps').valueAsNumber);
            } else if (Object.hasOwn(hints, mode)) {
                if (!el('gapOptions').hidden && !el('gapLimit').checkValidity()) throw new Error('Enter a gap from 0 to 60000 ms.');
                if (mode === 'sync' && (!el('syncFirst').checkValidity() || !el('syncLast').checkValidity()))
                    throw new Error('Check both cue times.');
                changes = app.PreviewTimingTool(mode, Number(el('gapLimit').value) || 0,
                    Number(el('syncFirst').value), Number(el('syncLast').value));
            } else if (mode !== 'fix') {
                changes = app.PreviewTextTool(mode, el('caseStyle').value);
            } else {
                const chosen = Array.from(el('fixes').querySelectorAll('input:checked'), input => input.value);
                changes = app.PreviewFixes(chosen.join(','));
            }
            const n = changes.length / 3;
            el('summary').textContent = n ? n + (n === 1 ? ' cue will change' : ' cues will change') : 'No changes for this selection';
            el('applyBatch').disabled = !n;
            displayMore();
        } catch (error) {
            el('summary').textContent = error.message.split('\n')[0];
        }
    }

    function chooseWord() {
        const word = el('unknown').value;
        el('query').value = word;
        el('suggestions').replaceChildren();
        const suggestions = word ? app.Suggestions(word) : [];
        el('replacement').value = suggestions[0] ?? word;
        for (const value of suggestions) {
            const button = document.createElement('button');
            button.textContent = value;
            button.onclick = () => { el('replacement').value = value; preview({ target: button }); };
            el('suggestions').append(button);
        }
    }

    function open(tool) {
        menu.hidePopover();
        document.querySelector('video').pause();
        mode = tool;
        el('batchTitle').textContent = el(mode).textContent;
        el('toolHint').textContent = hints[mode] || '';
        const { number, cues } = toolSelection();
        el('scope').value = 'all';
        el('scope').options[1].textContent = 'Current cue (#' + number + ')';
        el('scope').options[2].textContent = 'Cue #' + number + ' to end';
        el('rangeFirst').max = el('rangeLast').max = cues.length;
        el('rangeFirst').value = number;
        el('rangeLast').value = cues.length;
        el('gapOptions').hidden = !['bridge', 'duplicates', 'minimumGap'].includes(mode);
        el('gapTitle').textContent = mode === 'minimumGap' ? 'Minimum gap (ms)' : 'Maximum gap (ms)';
        el('gapLimit').value = mode === 'minimumGap' ? settings.rules[7] : 250;
        el('mergeOptions').hidden = !merges.includes(mode);
        el('mergeLengthLabel').hidden = mode === 'sameTime';
        el('mergeGapTitle').textContent = mode === 'sameTime' ? 'Start and end tolerance (ms)' : 'Gap below (ms)';
        el('mergeGap').value = mode === 'sameTime' ? 0 : 250;
        el('mergeLength').value = Math.max(2, Math.min(1000, settings.rules[0] * settings.rules[1]));
        el('formatOptions').hidden = mode !== 'formatting';
        el('unicodeOptions').hidden = mode !== 'unicode';
        el('symbolReplacement').value = '';
        el('durationOptions').hidden = mode !== 'durations';
        durationFields();
        el('syncOptions').hidden = mode !== 'sync';
        el('conversion').hidden = mode !== 'convert';
        el('caseOptions').hidden = mode !== 'casing';
        el('fixes').hidden = mode !== 'fix';
        el('shift').hidden = mode !== 'adjust';
        el('search').hidden = mode !== 'find' && mode !== 'spell';
        el('unknownLabel').hidden = mode !== 'spell';
        el('suggestions').replaceChildren();
        el('match').checked = el('whole').checked = mode === 'spell';
        el('query').value = el('replacement').value = '';
        dialog.showModal();
        dialog.scrollTop = 0;
        preview();
    }

    for (const tool of ['find', 'spell', 'durations', 'adjust', 'fix', 'balance', 'unbreak', 'strip', 'casing', 'convert', 'formatting', 'unicode', ...merges, ...Object.keys(hints)]) el(tool).onclick = () => open(tool);
    el('unknown').oninput = chooseWord;
    dialog.oninput = preview;
    el('more').onclick = displayMore;
    el('closeBatch').onclick = () => dialog.close();
    el('applyBatch').onclick = () => { app.ApplyPreview(); dialog.close(); };
}
