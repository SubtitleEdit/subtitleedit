// package-offline.cjs prepends the published asset hashes and build version.
const scope = self.registration.scope;
const prefix = 'subtitle-edit:' + scope + ':';
const cacheName = prefix + version;
const files = new Map(Object.keys(assets).map(name => [new URL(name, scope).href, name]));

async function fillCache() {
    const cache = await caches.open(cacheName);
    const saved = new Set((await cache.keys()).map(request => request.url));
    const missing = [...files.keys()].filter(url => !saved.has(url));
    // Limit parallel downloads on tablets. Never activate a partial build.
    for (let i = 0; i < missing.length; i += 6) {
        await cache.addAll(missing.slice(i, i + 6).map(url =>
            new Request(url, { cache: 'reload', integrity: assets[files.get(url)] })));
    }
}

self.addEventListener('install', event => {
    event.waitUntil(fillCache().catch(async error => {
        await caches.delete(cacheName);
        throw error;
    }));
});

// A registration can survive removal of cached files. Verify and repair missing entries.
self.addEventListener('message', event => {
    if (event.data !== 'check-offline' || !event.ports.length) return;
    const port = event.ports[0];
    event.waitUntil(fillCache().then(() => port.postMessage(true), () => port.postMessage(false)));
});

// Let existing tabs finish editing on their original version before switching.
self.addEventListener('activate', event => {
    event.waitUntil((async () => {
        const keys = await caches.keys();
        await Promise.all(keys.filter(key => key.startsWith(prefix) && key !== cacheName)
            .map(key => caches.delete(key)));
        await self.clients.claim();
    })());
});

self.addEventListener('fetch', event => {
    const request = event.request;
    if (request.method !== 'GET' || !request.url.startsWith(scope)) return;
    const url = new URL(request.url);
    url.search = '';
    url.hash = '';
    const key = url.href === scope ? new URL('index.html', scope).href : url.href;
    if (!files.has(key)) return;
    event.respondWith(caches.match(key, { cacheName }).then(response => response || fetch(request)));
});
