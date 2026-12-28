// Cache only build-listed public assets. Never cache runtime responses or replay requests.
self.importScripts('./service-worker-assets.js');
const prefix = 'lumos-shell-';
const cacheName = prefix + self.assetsManifest.version;
const baseUrl = new URL(self.registration.scope);
const routePaths = new Set(['', 'onboarding', 'avatars', 'chat', 'devices', 'tasks', 'approvals', 'settings', 'login', 'not-found', 'memory', 'history']);
const shellFiles = new Set(['index.html', 'css/app.css', 'js/preferences.js', 'js/register-worker.js',
    'manifest.webmanifest', 'images/lumos-logo.png', 'images/avatars/lumos-avatar-male.png', 'images/avatars/lumos-avatar-female.png']);

/** Returns a scope-relative static asset path or null. No API/auth/data/config files are eligible. */
function staticPath(url) {
    if (url.origin !== baseUrl.origin || url.search || !url.pathname.startsWith(baseUrl.pathname)) return null;
    const path = url.pathname.slice(baseUrl.pathname.length);
    return shellFiles.has(path) || /^_framework\/[a-zA-Z0-9._/-]+\.(?:wasm|js|json|dat|blat|dll)$/.test(path) ? path : null;
}
const assets = self.assetsManifest.assets.filter(asset => staticPath(new URL(asset.url, baseUrl)) !== null);
const assetUrls = new Set(assets.map(asset => new URL(asset.url, baseUrl).href));

self.addEventListener('install', event => event.waitUntil(installShell()));
self.addEventListener('activate', event => event.waitUntil(activateShell()));
self.addEventListener('fetch', event => {
    const request = event.request;
    const url = new URL(request.url);
    if (request.method !== 'GET' || request.headers.has('Authorization') || url.origin !== baseUrl.origin
        || url.search || !url.pathname.startsWith(baseUrl.pathname)) return;
    const route = url.pathname.slice(baseUrl.pathname.length).replace(/\/$/, '');
    const navigation = request.mode === 'navigate' && routePaths.has(route);
    if (!navigation && !assetUrls.has(url.href)) return;
    event.respondWith(readShell(request, navigation));
});

/** Integrity-checked public build assets only. No runtime cache writes. */
async function installShell() {
    const cache = await caches.open(cacheName);
    await cache.addAll(assets.map(asset => new Request(new URL(asset.url, baseUrl), {
        integrity: asset.hash, cache: 'no-cache', credentials: 'omit'
    })));
}
/** Delete only older LUMOS shell versions; updates wait for all older tabs to close. */
async function activateShell() {
    await Promise.all((await caches.keys()).filter(key => key.startsWith(prefix) && key !== cacheName).map(key => caches.delete(key)));
}
/** Known app routes receive only static index.html; other eligible requests receive an exact asset. */
async function readShell(request, navigation) {
    const cache = await caches.open(cacheName);
    return await cache.match(navigation ? new URL('index.html', baseUrl).href : request) || fetch(request);
}
