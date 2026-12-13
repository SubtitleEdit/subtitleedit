const el = id => document.getElementById(id);
const prefix = 'subtitleEdit.draft.v1.';
const preference = 'subtitleEdit.autosave';

// One atomic record per editing session. A synchronous flush also works during pagehide.
export function initDrafts(snapshot, restore) {
    const dialog = el('drafts');
    const enabled = el('autosave');
    let key, timer;
    function message(value) {
        el('draftState').textContent = value;
        el('draftMessage').textContent = value;
    }
    function failure() {
        message('Autosave unavailable. Download your subtitles.');
        el('draftButton').textContent = 'Drafts ⚠';
    }
    function flush() {
        if (!timer) return;
        clearTimeout(timer);
        timer = null;
        if (!enabled.checked) return;
        try {
            const data = snapshot();
            if (!data) return;
            key ??= prefix + crypto.randomUUID();
            localStorage.setItem(key, JSON.stringify({ ...data, updated: Date.now() }));
            message('Autosaved ' + new Date().toLocaleTimeString());
            el('draftButton').textContent = 'Drafts';
        } catch { failure(); }
    }
    function schedule() {
        if (enabled.checked && !timer) timer = setTimeout(flush, 500);
    }
    function reset() {
        clearTimeout(timer);
        timer = null;
        key = null;
        message(enabled.checked ? '' : 'Autosave off');
    }
    function list() {
        const container = el('draftList');
        container.replaceChildren();
        const drafts = [];
        try {
            for (const id of Object.keys(localStorage).filter(k => k.startsWith(prefix))) {
                let data;
                try { data = JSON.parse(localStorage.getItem(id)); } catch { /* Allow removing a damaged record. */ }
                if (!Array.isArray(data?.sources) || !Array.isArray(data?.times)) data = null;
                drafts.push({ id, data });
            }
        } catch { failure(); return; }
        drafts.sort((a, b) => (b.data?.updated || 0) - (a.data?.updated || 0));
        if (!drafts.length) container.textContent = 'No local drafts yet.';
        for (const { id, data } of drafts) {
            const row = document.createElement('div');
            const title = document.createElement('span');
            title.textContent = data ? data.name + ' · ' + data.sources.length + ' cues' : 'Unreadable draft';
            const details = document.createElement('small');
            if (data) details.textContent = new Date(data.updated).toLocaleString();
            title.append(details);
            const open = document.createElement('button');
            open.textContent = 'Restore';
            open.disabled = !data;
            open.onclick = () => {
                try {
                    if (restore(data)) {
                        dialog.close();
                        message('Draft restored');
                    }
                } catch { message('Could not restore this draft.'); }
            };
            const remove = document.createElement('button');
            remove.textContent = 'Delete';
            remove.onclick = () => {
                if (!confirm('Delete this local draft?')) return;
                try {
                    localStorage.removeItem(id);
                    if (key === id) reset();
                    list();
                } catch { failure(); }
            };
            row.append(title, open, remove);
            container.append(row);
        }
        el('draftButton').textContent = drafts.length ? 'Drafts (' + drafts.length + ')' : 'Drafts';
    }
    try { enabled.checked = localStorage.getItem(preference) !== 'off'; } catch { failure(); }
    enabled.onchange = () => {
        try {
            localStorage.setItem(preference, enabled.checked ? 'on' : 'off');
            message(enabled.checked ? 'Autosave on' : 'Autosave off');
            if (enabled.checked) schedule();
        } catch { failure(); }
    };
    el('draftButton').disabled = false;
    el('draftButton').onclick = () => { flush(); list(); dialog.showModal(); };
    window.addEventListener('pagehide', flush);
    document.addEventListener('visibilitychange', () => { if (document.hidden) flush(); });
    list();
    return { schedule, flush, reset };
}
