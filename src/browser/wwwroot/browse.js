const el = id => document.getElementById(id);

export function initBrowse(documentState, goTo) {
    const dialog = el('browseDialog');
    const input = el('filterText');
    function filter() {
        const { cues, warnings, marks } = documentState();
        const query = input.value.trim().toLowerCase();
        const results = el('foundList');
        results.replaceChildren();
        let count = 0;
        cues.forEach(({ cue, value }, i) => {
            if (el('onlyBookmarks').checked && !marks.has(i)) return;
            if (el('onlyIssues').checked && !warnings[i]) return;
            if (/^#\d+$/.test(query) ? i + 1 !== Number(query.slice(1)) : !value.toLowerCase().includes(query)) return;
            if (++count > 150) return;
            const button = document.createElement('button');
            button.textContent = (marks.has(i) ? '★ ' : '') + '#' + (i + 1) + ' · ' + cue.startTime.toFixed(3) + ' s  ' + value;
            if (warnings[i]) {
                const details = document.createElement('small');
                details.textContent = warnings[i];
                button.append(details);
            }
            button.onclick = () => { dialog.close(); goTo(i); };
            results.append(button);
        });
        el('foundCount').textContent = count + (count === 1 ? ' match' : ' matches') + (count > 150 ? ' · Showing the first 150' : '');
    }
    el('browse').onclick = () => {
        el('fileMenu').hidePopover();
        filter();
        dialog.showModal();
        input.select();
    };
    input.oninput = el('onlyBookmarks').onchange = el('onlyIssues').onchange = filter;
    input.onkeydown = event => { if (event.key === 'Enter') el('foundList').firstElementChild?.click(); };
    el('statistics').onclick = () => {
        el('fileMenu').hidePopover();
        const { cues, warnings } = documentState();
        const stats = el('stats');
        stats.replaceChildren();
        let words = 0, characters = 0, lines = 0, seconds = 0, longest = 0;
        for (const { cue, value } of cues) {
            words += value.trim().split(/\s+/).length;
            seconds += cue.endTime - cue.startTime;
            for (const line of value.split('\n')) {
                const length = [...line].length;
                lines++;
                characters += length;
                longest = Math.max(longest, length);
            }
        }
        for (const [label, value] of Object.entries({
            Cues: cues.length, Lines: lines, Words: words, Characters: characters,
            'Longest line': longest, 'Total cue time': seconds.toFixed(2) + ' s',
            'Mean duration': (seconds / cues.length).toFixed(2) + ' s',
            'Characters per second': (characters / seconds).toFixed(1), 'Cues with issues': warnings.filter(Boolean).length
        })) {
            const dt = document.createElement('dt'), dd = document.createElement('dd');
            dt.textContent = label;
            dd.textContent = value;
            stats.append(dt, dd);
        }
        el('statsDialog').showModal();
    };
}
