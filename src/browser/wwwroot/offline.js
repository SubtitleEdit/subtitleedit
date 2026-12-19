const dialog = document.querySelector('#offline');
const status = document.querySelector('#offlineStatus');
const prepare = document.querySelector('#prepareOffline');
const worker = new URL('./offline-worker.js', location.href);
const supported = 'serviceWorker' in navigator && window.isSecureContext;
let busy = false;

function show(message, action = '') {
    status.textContent = message;
    prepare.hidden = !action;
    if (action) prepare.textContent = action;
}

function waitForInstall(worker) {
    return new Promise((resolve, reject) => {
        function changed() {
            if (worker.state === 'redundant') reject(new Error('Offline installation failed'));
            else if (['installed', 'activating', 'activated'].includes(worker.state)) resolve();
            else return;
            worker.removeEventListener('statechange', changed);
        }
        worker.addEventListener('statechange', changed);
        changed();
    });
}

function verifyCache(serviceWorker) {
    return new Promise((resolve, reject) => {
        const channel = new MessageChannel();
        const timer = setTimeout(() => {
            channel.port1.close();
            reject(new Error('Offline verification timed out'));
        }, 60000);
        channel.port1.onmessage = event => {
            clearTimeout(timer);
            channel.port1.close();
            if (event.data) resolve();
            else reject(new Error('Incomplete offline cache'));
        };
        serviceWorker.postMessage('check-offline', [channel.port2]);
    });
}

async function prepareOffline() {
    if (busy) return;
    if (!supported) return show('Offline access needs HTTPS or localhost and a browser with service workers.');
    busy = true;
    show('Preparing offline access… Keep the editor open.');
    try {
        let registration = await navigator.serviceWorker.getRegistration();
        if (registration?.active?.scriptURL !== worker.href) {
            registration = await navigator.serviceWorker.register(worker, { updateViaCache: 'none' });
        }
        if (registration.installing?.scriptURL === worker.href) await waitForInstall(registration.installing);
        const { active, waiting } = registration;
        if (waiting?.scriptURL === worker.href && active) {
            // Either cache can lose files while the old tab keeps the update waiting.
            await verifyCache(waiting);
            const reopen = 'Close all editor windows and reopen to use the new version.';
            if (active.scriptURL === worker.href) {
                try {
                    await verifyCache(active);
                } catch {
                    // The server may no longer have files matching the old build's hashes.
                    return show('The current version is missing offline files. ' + reopen, 'Retry');
                }
            }
            show('Update downloaded. ' + reopen);
        } else if (active?.scriptURL === worker.href || waiting?.scriptURL === worker.href) {
            await verifyCache((await navigator.serviceWorker.ready).active);
            show('Ready offline. Try reopening the editor without Wi-Fi before travelling.');
        } else {
            throw new Error('Offline worker unavailable');
        }
    } catch (error) {
        console.warn(error);
        show('Could not prepare offline access. Check your connection and free space, then try again.', 'Retry');
    } finally {
        busy = false;
    }
}

export function initOffline() {
    // Only the packaged site has a complete list of fingerprinted runtime files.
    if (!document.querySelector('link[rel="manifest"]')) return;
    const access = document.querySelector('#offlineAccess');
    access.hidden = false;
    access.onclick = () => {
        document.querySelector('#fileMenu').hidePopover();
        dialog.showModal();
        if (prepare.hidden) prepareOffline();
    };
    prepare.onclick = prepareOffline;
    window.addEventListener('online', prepareOffline);
    prepareOffline();
}
