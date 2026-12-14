import { provideAudio } from './web-audio.js';
const el = id => document.getElementById(id);
const dialog = el('transcription');
const status = el('progress');
let worker, file, result;

export function setSource(source) {
    worker?.terminate();
    file = source;
    el('speech').disabled = !source;
    dialog.close();
}

function stamp(seconds) {
    return new Date(Math.round(seconds * 1000)).toISOString().slice(11, 23).replace('.', ',');
}

export function initTranscription(video, useResult) {
    for (const language of ['Arabic','Chinese','Danish','Dutch','English','Finnish','French','German','Hindi','Italian','Japanese','Korean','Norwegian','Polish','Portuguese','Russian','Spanish','Swedish','Turkish','Ukrainian']) {
        el('language').add(new Option(language, language.toLowerCase()));
    }

    function stop() {
        worker?.terminate();
        worker = null;
        el('stop').textContent = 'Close';
        el('transcribe').disabled = el('language').disabled = false;
    }

    el('speech').onclick = () => {
        video.pause();
        status.textContent = '';
        el('use').hidden = el('preview').hidden = true;
        dialog.showModal();
    };
    dialog.onclose = stop;
    el('stop').onclick = () => dialog.close();
    el('use').onclick = () => {
        if (useResult(file.name.replace(/\.[^.]*$/, '') + '.srt', result)) dialog.close();
    };
    el('transcribe').onclick = () => {
        el('use').hidden = el('preview').hidden = true;
        el('transcribe').disabled = el('language').disabled = true;
        el('stop').textContent = 'Cancel';
        status.textContent = 'Loading Whisper Tiny…';
        const job = worker = new Worker('./speech.js', { type: 'module' });
        job.onerror = () => {
            if (job !== worker) return;
            stop();
            status.textContent = 'Could not load the speech engine.';
        };
        job.onmessage = ({ data }) => {
            if (job !== worker) return;
            if (data.webAudio) {
                status.textContent = 'Decoding with Web Audio…';
                return provideAudio(job, file, video.duration, data.channels, () => worker === job);
            }
            if (data.status) { status.textContent = data.status; return; }
            stop();
            if (data.error || !data.cues?.length) {
                status.textContent = data.error || 'No speech detected.';
                return;
            }
            result = data.cues.map(({ start, end, text }, index) =>
                (index + 1) + '\n' + stamp(start) + ' --> ' + stamp(end) + '\n' + text).join('\n\n');
            el('preview').value = result;
            el('preview').hidden = el('use').hidden = false;
            status.textContent = data.cues.length + ' cues. Using these subtitles will replace the open list.';
        };
        job.postMessage({ file, duration: video.duration, language: el('language').value });
    };
}
