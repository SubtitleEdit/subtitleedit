import { settings } from './settings.js';

const el = id => document.getElementById(id);
export const formats = [];
export const defaultFormatIndex = () => Math.max(0, formats.findIndex(f => f.label === settings.defaultFormat));
const extensions = new Set(['.sup']);
export const isSubtitle = file => extensions.has(file.name.slice(file.name.lastIndexOf('.')).toLowerCase());

export async function decode(file) {
    const bytes = new Uint8Array(await file.arrayBuffer());
    const encoding = ['', 'utf-8', 'windows-1252', 'windows-1250', 'windows-1251', 'shift_jis'][settings.encoding];
    if (encoding) return new TextDecoder(encoding).decode(bytes);
    if (bytes[0] === 255 && bytes[1] === 254) return new TextDecoder('utf-16le').decode(bytes);
    if (bytes[0] === 254 && bytes[1] === 255) return new TextDecoder('utf-16be').decode(bytes);
    try { return new TextDecoder('utf-8', { fatal: true }).decode(bytes); }
    catch { return new TextDecoder('windows-1252').decode(bytes); }
}

export function initFiles(app, name, sourceFormat, beginSave) {
    const data = app.FormatList();
    const select = el('fileFormat');
    const dialog = el('exportDialog');
    const filename = el('exportName');
    for (let i = 0; i < data.length; i += 2) {
        const label = data[i];
        const suffixes = data[i + 1].split(' ').map(ext => '.' + ext);
        const ext = suffixes[0];
        select.add(new Option(label + ' (' + ext + ')', formats.length));
        formats.push({ label, ext });
        for (const suffix of suffixes) extensions.add(suffix);
    }
    // Files can disable .srt even when explicitly listed in accept. iPadOS
    // also presents a desktop Mac user agent when requesting desktop sites.
    const appleMobile = /iPad|iPhone|iPod/.test(navigator.userAgent) ||
        (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
    if (!appleMobile) el('subs').accept = [...extensions].join(',');
    const base = () => name().replace(/\.[^.]*$/, '') + '.edited';
    function download(index, basename, fps, crlf, bom) {
        app.SetFps(fps);
        let content;
        try { content = app.ExportFormat(index); }
        finally { app.SetFps(settings.fps); }
        content = content.replace(/^(<\?xml[^>]*encoding=["'])utf-16/i, '$1utf-8');
        if (!content.trim()) throw new Error('Empty export');
        content = content.replace(/\r?\n/g, crlf ? '\r\n' : '\n');
        const saved = beginSave();
        const filename = basename + formats[index].ext;
        // The iPad Home Screen download preview appends .txt to text/plain files.
        const file = new File([bom ? '\uFEFF' : '', content], filename,
            { type: appleMobile ? '' : 'text/plain;charset=utf-8' });
        if (appleMobile && navigator.standalone && navigator.canShare?.({ files: [file] })) {
            navigator.share({ files: [file] }).then(saved).catch(error => {
                if (error.name !== 'AbortError') el('status').textContent = 'Could not share the subtitle file.';
            });
            return;
        }
        const link = document.createElement('a');
        link.href = URL.createObjectURL(file);
        link.download = filename;
        link.click();
        setTimeout(() => URL.revokeObjectURL(link.href), 30000);
        saved();
    }
    el('save').onclick = () => {
        const index = defaultFormatIndex();
        try { download(index, base(), settings.fps, false, false); }
        catch { el('status').textContent = 'Could not save subtitles. Try File → Save as.'; }
    };
    el('saveAs').onclick = () => {
        el('fileMenu').hidePopover();
        select.value = sourceFormat();
        filename.value = base() + formats[select.value].ext;
        el('exportFps').value = settings.fps;
        el('exportError').textContent = '';
        dialog.showModal();
    };
    select.onchange = () => {
        filename.value = filename.value.replace(/\.[^.]*$/, '') + formats[select.value].ext;
    };
    el('cancelSave').onclick = () => dialog.close();
    el('exportForm').onsubmit = event => {
        event.preventDefault();
        const ext = formats[select.value].ext;
        let stem = filename.value.trim().replace(/[\\/]/g, '_');
        if (stem.toLowerCase().endsWith(ext)) stem = stem.slice(0, -ext.length);
        try {
            download(+select.value, stem || base(), el('exportFps').valueAsNumber, el('endings').value === 'crlf', el('bom').checked);
            dialog.close();
        } catch { el('exportError').textContent = 'Could not export this format. Try another format or frame rate.'; }
    };
    document.addEventListener('keydown', event => {
        if (!(event.metaKey || event.ctrlKey) || document.querySelector('dialog[open]')) return;
        const id = { s: event.shiftKey ? 'saveAs' : 'save', o: 'load', f: 'browse' }[event.key.toLowerCase()];
        if (!id || el(id).disabled) return;
        event.preventDefault();
        document.activeElement.blur();
        el(id).click();
    });
}
