const el = id => document.getElementById(id);
const ruleFields = ['chars', 'lines', 'optimal', 'maxCps', 'wpm', 'minMs', 'maxMs', 'gap'];
const key = 'subtitleEdit.browser.preferences.v1';
export const settings = { follow: true, step: 1 };

export function initSettings(app, video, refresh, formats) {
    const dialog = el('preferences');
    const format = el('defaultFormat');
    for (const { label, ext } of formats) format.add(new Option(label + ' (' + ext + ')', label));
    const names = app.ProfileNames();
    for (const name of names) el('profile').add(new Option(name, name));
    el('profile').add(new Option('Custom', 'custom'));
    const defaults = { defaultFormat: formats[0].label, profile: names[0], rules: app.ProfileValues(0), counter: 0, speed: 1, step: 1, fps: 25, encoding: 0, amplitude: 1, style: 0, theme: 0, size: 1.15, follow: true, scrubEdges: false };
    const choices = ['counter', 'speed', 'step', 'style', 'size', 'theme', 'fps', 'encoding', 'amplitude'];

    function fill(config) {
        format.value = config.defaultFormat;
        if (!format.value) format.value = defaults.defaultFormat;
        el('profile').value = config.profile;
        ruleFields.forEach((id, i) => el(id).value = config.rules[i]);
        for (const id of choices) el(id).value = config[id];
        el('follow').checked = config.follow;
        el('scrubEdges').checked = config.scrubEdges;
    }

    function apply(config) {
        Object.assign(settings, config);
        const { label, ext } = formats.find(f => f.label === config.defaultFormat);
        const save = el('save');
        const suffix = ext.slice(1).toUpperCase();
        const shared = formats.filter(f => f.ext === ext).length > 1;
        save.querySelector('span').textContent = 'Save ' + (shared ? label : suffix);
        save.title = 'Save ' + label + ' (' + ext + ')';
        save.setAttribute('aria-label', save.querySelector('span').textContent);
        document.documentElement.dataset.theme = config.theme;
        const css = getComputedStyle(document.documentElement);
        const colors = ['panel','fg','warning','selected','wave-bg','wave','block','handle'];
        app.SetTheme(config.theme === 1, ...colors.map(key => css.getPropertyValue('--' + key).trim()));
        app.SetFps(config.fps);
        app.Configure(config.rules, config.counter, config.style, config.amplitude);
        video.defaultPlaybackRate = video.playbackRate = config.speed;
        document.querySelector('#captionStyle').textContent =
            'video::cue {font-size:' + config.size + 'em}';
        refresh();
    }

    function read() {
        const config = { defaultFormat: format.value, profile: el('profile').value, rules: ruleFields.map(id => el(id).valueAsNumber), follow: el('follow').checked, scrubEdges: el('scrubEdges').checked };
        for (const id of choices) config[id] = Number(el(id).value);
        return config;
    }

    function valid() {
        el('optimal').setCustomValidity(+el('optimal').value > +el('maxCps').value ? 'Optimal CPS must be at or below maximum CPS.' : '');
        el('minMs').setCustomValidity(+el('minMs').value > +el('maxMs').value ? 'Minimum duration exceeds maximum duration.' : '');
        return el('options').checkValidity() && choices.every(id => el(id).value !== '');
    }

    el('profile').onchange = () => {
        const index = names.indexOf(el('profile').value);
        if (index >= 0) {
            ruleFields.forEach((id, i) => el(id).value = app.ProfileValues(index)[i]);
            el('counter').value = '0';
            valid();
        }
    };
    for (const id of [...ruleFields, 'counter']) {
        el(id).oninput = () => { el('profile').value = 'custom'; valid(); };
    }
    el('settings').disabled = false;
    el('settings').onclick = () => { fill(settings); valid(); dialog.showModal(); dialog.scrollTop = 0; };
    el('reset').onclick = () => { fill(defaults); valid(); };
    el('cancel').onclick = () => dialog.close();
    el('options').onsubmit = event => {
        event.preventDefault();
        if (!valid()) return el('options').reportValidity();
        apply(read());
        try { localStorage.setItem(key, JSON.stringify(settings)); } catch { /* Session-only settings. */ }
        dialog.close();
    };
    try {
        fill({ ...defaults, ...JSON.parse(localStorage.getItem(key)) });
        if (valid()) return apply(read());
    } catch { /* First run or unavailable storage. */ }
    apply(defaults);
}
