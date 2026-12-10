// Service worker for the installable app (PWA).
// - Pages (certificates, student details) always come from the server and are NEVER stored on the device.
// - Styles, scripts, images, icons, fonts and the PDF libraries are kept on the device so pages open faster.
// - Without internet, opening a page shows offline.html instead of the browser's error.
// Change VERSION when this file's caching rules change; old caches are then removed.
const VERSION = 'certificates-v3'; // v3: portal icons blend both branches' colours
const OFFLINE_URL = '/offline.html';
const PRECACHE = [OFFLINE_URL, '/icons/icon-192.png', '/icons/icon-512.png', '/images/portal-emblem.svg', '/css/site.css'];

// Libraries and fonts from these hosts can be kept (they never change for a given address).
const CDN_HOSTS = ['fonts.googleapis.com', 'fonts.gstatic.com', 'cdnjs.cloudflare.com', 'unpkg.com'];

self.addEventListener('install', event => {
    event.waitUntil(caches.open(VERSION).then(cache => cache.addAll(PRECACHE)).then(() => self.skipWaiting()));
});

self.addEventListener('activate', event => {
    event.waitUntil(
        caches.keys()
            .then(keys => Promise.all(keys.filter(k => k !== VERSION).map(k => caches.delete(k))))
            .then(() => self.clients.claim()));
});

self.addEventListener('fetch', event => {
    const request = event.request;
    if (request.method !== 'GET') return; // forms (issue, send, sign in) always go straight to the server

    const url = new URL(request.url);

    // Pages: always from the network; offline page only when there is no connection.
    if (request.mode === 'navigate') {
        event.respondWith(fetch(request).catch(() => caches.match(OFFLINE_URL)));
        return;
    }

    const sameOriginStatic = url.origin === self.location.origin && /^\/(css|js|images|icons|lib)\//.test(url.pathname);
    const cdn = CDN_HOSTS.includes(url.hostname);
    if (!sameOriginStatic && !cdn) return; // everything else (exports, data, downloads): normal network

    // Show the stored copy at once and refresh it in the background.
    event.respondWith(caches.open(VERSION).then(async cache => {
        const cached = await cache.match(request);
        const network = fetch(request).then(response => {
            if (response.ok || response.type === 'opaque') cache.put(request, response.clone());
            return response;
        }).catch(() => cached);
        return cached || network;
    }));
});
