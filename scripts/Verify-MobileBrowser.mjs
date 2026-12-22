// Isolated headless Chrome verification. No owner browser profile, backend, credentials or AI requests.
// Usage: node scripts/Verify-MobileBrowser.mjs [--published]. Requires installed Chrome; no downloaded tooling.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { mkdir, mkdtemp, readFile, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const repository = fileURLToPath(new URL('../', import.meta.url));
const artifacts = path.join(repository, 'artifacts/task0301');
await mkdir(path.join(artifacts, 'browser-profiles'), { recursive: true });
const profile = await mkdtemp(path.join(artifacts, 'browser-profiles/isolated-'));
const published = process.argv.includes('--published');
if (process.argv.slice(2).some(arg => arg !== '--published')) throw new Error('Only --published is supported.');
const base = published ? 'http://127.0.0.1:5181' : 'http://127.0.0.1:5180';
const screenshots = path.join(repository, 'docs/images/task0301');
await mkdir(screenshots, { recursive: true });
const browserTemp = path.join(artifacts, 'browser-temp');
await mkdir(browserTemp, { recursive: true });
const chrome = spawn('C:/Program Files/Google/Chrome/Application/chrome.exe', [
    '--headless=new', '--remote-debugging-port=0', '--remote-debugging-address=127.0.0.1',
    '--user-data-dir=' + profile, '--no-first-run', '--no-default-browser-check', '--disable-extensions',
    '--disable-background-networking', 'about:blank'
], { windowsHide: true, stdio: 'ignore', env: { SystemRoot: process.env.SystemRoot, TEMP: browserTemp, TMP: browserTemp } });
let launchError = false;
chrome.on('error', () => { launchError = true; });
const evidence = [];
let socket;
const pending = new Map();
let nextId = 0;
let sessionId;
let completedNavigations = 0;
let activeRoute = '/';
const exceptions = [];
const consoleErrors = [];
const destinations = new Set();

/** Bounded deterministic-condition polling; time alone never constitutes success. */
async function until(check, label, timeout = 45000) {
    const end = Date.now() + timeout;
    while (Date.now() < end) {
        if (await check()) return;
        await new Promise(resolve => setTimeout(resolve, 100));
    }
    throw new Error('Timed out: ' + label);
}

/** Sends fixed development-test CDP methods only to this script's isolated browser. */
function call(method, params = {}, session = sessionId) {
    return new Promise((resolve, reject) => {
        const id = ++nextId;
        const timeout = setTimeout(() => { pending.delete(id); reject(new Error('Browser operation timed out: ' + method)); }, 20000);
        pending.set(id, { resolve, reject, timeout });
        socket.send(JSON.stringify({ id, method, params, ...(session ? { sessionId: session } : {}) }));
    });
}

/** Evaluates application DOM assertions; never accesses owner profiles, files or credentials. */
async function evaluate(expression) {
    const result = await call('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
    if (result.exceptionDetails) throw new Error('Browser assertion expression failed.');
    return result.result.value;
}

/** Loads a known local route and waits for the actual Blazor shell to render. */
async function navigate(route) {
    activeRoute = route;
    const previousLoads = completedNavigations;
    await call('Page.navigate', { url: base + route });
    await until(() => completedNavigations > previousLoads, 'new document load ' + route);
    await until(() => evaluate("!!document.querySelector('.app-shell') && !!document.querySelector('h1') && getComputedStyle(document.body).backgroundColor === 'rgb(7, 13, 24)'"), 'styled Blazor route ' + route);
}

/** Waits for a new document before checking reload state; an older DOM cannot satisfy an offline assertion. */
async function reloadShell() {
    const previousLoads = completedNavigations;
    await call('Page.reload');
    await until(() => completedNavigations > previousLoads, 'new reload document ' + activeRoute);
    await until(() => evaluate("!!document.querySelector('.app-shell') && !!document.querySelector('h1')"), 'reloaded Blazor shell');
}

/** Applies an explicit portrait/landscape test viewport without claiming physical-device verification. */
async function viewport(width, height, mobile) {
    await call('Emulation.setDeviceMetricsOverride', {
        width, height, deviceScaleFactor: 1, mobile,
        screenOrientation: { type: width > height ? 'landscapePrimary' : 'portraitPrimary', angle: width > height ? 90 : 0 }
    });
}

/** Captures actual rendered pixels; writes no owner content because the browser is a new isolated profile. */
async function screenshot(name) {
    if (!published) return; // Keep owner-review screenshots from the final published build only.
    const result = await call('Page.captureScreenshot', { format: 'png', captureBeyondViewport: false });
    await writeFile(path.join(screenshots, name + '.png'), Buffer.from(result.data, 'base64'));
}

/** Checks loaded approved PNGs retain their natural 3:4 content with contain fitting and no appearance transforms. */
async function verifyPortraits(count = 1) {
    await until(() => evaluate("document.querySelectorAll('.human-portrait').length === " + count + " && [...document.querySelectorAll('.human-portrait')].every(image => image.complete && image.naturalWidth === 1086 && image.naturalHeight === 1448)"), 'approved static portraits loaded');
    assert.equal(await evaluate("[...document.querySelectorAll('.human-portrait')].every(image => { const style = getComputedStyle(image); const box = image.getBoundingClientRect(); return style.objectFit === 'contain' && style.filter === 'none' && style.transform === 'none' && style.opacity === '1' && box.width > 0 && box.height > 0; })"), true);
}

/** Records one verified assertion group for the owner report. */
function verified(message) { evidence.push(message); console.log('MOBILE BROWSER: ' + message); }

try {
    let debug;
    await until(async () => {
        if (launchError) throw new Error('Installed Chrome could not start.');
        try { debug = (await readFile(path.join(profile, 'DevToolsActivePort'), 'utf8')).trim().split(/\r?\n/); return debug.length === 2; }
        catch { return false; }
    }, 'isolated Chrome startup', 20000);
    socket = new WebSocket('ws://127.0.0.1:' + debug[0] + debug[1]);
    await new Promise((resolve, reject) => { socket.onopen = resolve; socket.onerror = () => reject(new Error('Isolated browser connection failed.')); });
    socket.onmessage = event => {
        const message = JSON.parse(event.data);
        if (message.id) {
            const item = pending.get(message.id);
            if (item) { clearTimeout(item.timeout); pending.delete(message.id); message.error ? item.reject(new Error('Unsupported browser operation: ' + message.error.code)) : item.resolve(message.result); }
        }
        if (message.method === 'Runtime.exceptionThrown') exceptions.push('Unhandled application exception');
        if (message.method === 'Page.loadEventFired') completedNavigations++;
        if (message.method === 'Log.entryAdded' && message.params.entry.level === 'error') consoleErrors.push('Browser console error');
        if (message.method === 'Network.requestWillBeSent') destinations.add(message.params.request.url);
    };
    const version = await call('Browser.getVersion', {}, null);
    console.log('MOBILE BROWSER VERSION: ' + version.product);
    const target = await call('Target.createTarget', { url: 'about:blank' }, null);
    const attached = await call('Target.attachToTarget', { targetId: target.targetId, flatten: true }, null);
    sessionId = attached.sessionId;
    await call('Page.enable');
    await call('Runtime.enable');
    await call('Network.enable');
    await call('Log.enable');
    await call('Network.setBlockedURLs', { urls: ['https://*', 'http://127.0.0.1:5140/*', 'http://localhost:5140/*'] });
    await viewport(1440, 1000, false);
    await navigate('/');
    await until(() => evaluate("document.querySelector('.brand img')?.complete && document.querySelector('.brand img').naturalWidth === 1254"), 'approved logo load', 10000);
    assert.equal(await evaluate("document.querySelector('.brand').innerText.includes('LUMOS')"), true);
    assert.equal(await evaluate("document.querySelector('.brand img').naturalWidth"), 1254);
    assert.equal(await evaluate("document.querySelector('.microphone-button').disabled"), true);
    assert.equal(await evaluate("document.querySelector('.avatar-portrait').dataset.avatar"), 'Female');
    await verifyPortraits();
    assert.equal(await evaluate("document.querySelectorAll('.placeholder-caption').length"), 0);
    assert.equal(await evaluate("document.documentElement.scrollWidth <= innerWidth"), true);
    await screenshot('home-desktop');
    verified('desktop launch, original logo, approved female portrait with unchanged aspect/appearance, disabled microphone and no overflow');

    await call('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Tab', code: 'Tab', windowsVirtualKeyCode: 9 });
    await call('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Tab', code: 'Tab', windowsVirtualKeyCode: 9 });
    assert.equal(await evaluate("document.activeElement.classList.contains('skip-link')"), true);
    verified('keyboard Tab reaches visible skip-to-content link');

    for (const route of ['/onboarding', '/avatars', '/chat', '/devices', '/tasks', '/approvals', '/settings', '/login', '/not-a-route']) {
        await navigate(route);
        assert.equal(await evaluate("document.documentElement.scrollWidth <= innerWidth"), true);
        if (route === '/avatars' || route === '/settings') {
            await verifyPortraits(2);
            assert.deepEqual(await evaluate("[...document.querySelectorAll('.human-portrait')].map(image => image.getAttribute('src')).sort()"), ['images/avatars/lumos-avatar-female.png', 'images/avatars/lumos-avatar-male.png']);
            assert.equal(await evaluate("document.body.innerText.includes('image pending')"), false);
            if (route === '/avatars') await screenshot('avatars-desktop');
        }
    }
    assert.equal(await evaluate("document.querySelector('h1').textContent.includes('Page not found')"), true);
    verified('all nine screens and unknown-route fallback render without horizontal overflow');

    await navigate('/settings');
    await evaluate("document.querySelectorAll('.avatar-option')[0].click()");
    await until(() => evaluate("JSON.parse(localStorage.getItem('lumos.ui-preferences.v1') || '{}').avatar === 'Male'"), 'male preference');
    await evaluate("document.querySelector('#language').value = 'Sinhala'; document.querySelector('#language').dispatchEvent(new Event('change',{bubbles:true}))");
    await until(() => evaluate("JSON.parse(localStorage.getItem('lumos.ui-preferences.v1')).language === 'Sinhala'"), 'language preference');
    await until(() => evaluate("document.querySelector('#language').value === 'Sinhala' && !document.querySelector('input[type=checkbox]').checked"), 'updated settings render');
    await evaluate("document.querySelector('input[type=checkbox]').click()");
    await until(() => evaluate("JSON.parse(localStorage.getItem('lumos.ui-preferences.v1')).reducedMotion === true"), 'motion preference');
    await navigate('/');
    assert.equal(await evaluate("document.querySelector('.avatar-portrait').dataset.avatar"), 'Male');
    await verifyPortraits();
    assert.equal(await evaluate("document.querySelector('.human-portrait').getAttribute('src')"), 'images/avatars/lumos-avatar-male.png');
    await screenshot('home-male-desktop');
    await viewport(390, 844, true);
    assert.equal(await evaluate("document.documentElement.scrollWidth <= innerWidth"), true);
    await screenshot('home-male-mobile');
    assert.equal(await evaluate("document.querySelector('.app-shell').classList.contains('reduce-motion')"), true);
    assert.deepEqual(await evaluate("Object.keys(JSON.parse(localStorage.getItem('lumos.ui-preferences.v1'))).sort()"), ['avatar', 'language', 'reducedMotion', 'version']);
    assert.deepEqual(await evaluate("Object.keys(localStorage)"), ['lumos.ui-preferences.v1']);
    verified('male selection, language and reduced-motion persist across page reload with only nonsecret schema');

    await navigate('/settings');
    await evaluate("document.querySelectorAll('.avatar-option')[1].click()");
    await until(() => evaluate("JSON.parse(localStorage.getItem('lumos.ui-preferences.v1')).avatar === 'Female'"), 'female switch');
    await viewport(390, 844, true);
    await verifyPortraits(2);
    await screenshot('settings-mobile');
    await navigate('/');
    assert.equal(await evaluate("document.querySelector('.avatar-portrait').dataset.avatar"), 'Female');
    await verifyPortraits();
    assert.equal(await evaluate("document.documentElement.scrollWidth <= innerWidth"), true);
    assert.equal(await evaluate("document.querySelector('.microphone-button').getBoundingClientRect().bottom < document.querySelector('.primary-navigation').getBoundingClientRect().top"), true);
    await screenshot('home-mobile');
    await viewport(844, 390, true);
    await verifyPortraits();
    assert.equal(await evaluate("document.documentElement.scrollWidth <= innerWidth"), true);
    await evaluate("document.querySelector('.assistant-panel').scrollIntoView({block:'start'})");
    await screenshot('home-landscape');
    verified('female switch and 390x844 portrait / 844x390 landscape layouts verified');

    await evaluate("document.querySelector('.human-portrait').dispatchEvent(new Event('error'))");
    await until(() => evaluate("!!document.querySelector('.placeholder-caption') && !document.querySelector('.human-portrait')"), 'failed-image fallback');
    assert.equal(await evaluate("document.querySelector('.placeholder-caption').innerText.includes('could not load')"), true);
    await navigate('/');
    await verifyPortraits();
    verified('image-load error safely falls back and valid portrait recovers on navigation without changing selection');

    await evaluate("localStorage.setItem('lumos.ui-preferences.v1','{corrupt')");
    await navigate('/');
    assert.equal(await evaluate("document.querySelector('.avatar-portrait').dataset.avatar"), 'Female');
    assert.equal(await evaluate("document.querySelector('.app-shell').classList.contains('reduce-motion')"), false);
    verified('corrupted persisted preferences recover to safe defaults');

    await navigate('/login');
    assert.equal(await evaluate("document.querySelector('button.primary').disabled"), true);
    assert.equal(await evaluate("document.querySelectorAll('input').length"), 0);
    await navigate('/chat');
    assert.equal(await evaluate("document.querySelector('textarea').disabled"), true);
    assert.equal(await evaluate("document.querySelector('.chat-composer button').disabled"), true);
    verified('login cannot grant a session; chat and voice cannot submit or capture data');

    const manifest = await call('Page.getAppManifest');
    assert.equal(manifest.errors.length, 0);
    assert.equal(JSON.parse(manifest.data).display, 'standalone');
    verified('browser parses standalone manifest with no manifest errors');

    if (published) {
        await navigate('/');
        await evaluate("navigator.serviceWorker.ready.then(() => true)");
        await call('Network.setCacheDisabled', { cacheDisabled: true });
        await reloadShell();
        await until(() => evaluate("!!navigator.serviceWorker.controller && !!document.querySelector('.app-shell')"), 'published worker control');
        const entries = await evaluate("caches.keys().then(async keys => (await Promise.all(keys.map(async key => (await (await caches.open(key)).keys()).map(r=>new URL(r.url).pathname)))).flat())");
        assert.ok(entries.length > 10);
        assert.ok(entries.includes('/images/avatars/lumos-avatar-male.png'));
        assert.ok(entries.includes('/images/avatars/lumos-avatar-female.png'));
        assert.ok(entries.every(entry => !['/api/', '/auth/', 'appsettings', 'conversation', '/tasks/', 'credentials'].some(term => entry.toLowerCase().includes(term))));
        await call('Network.emulateNetworkConditions', { offline: true, latency: 0, downloadThroughput: 0, uploadThroughput: 0 });
        await reloadShell();
        await until(() => evaluate("!!document.querySelector('.app-shell') && !!document.querySelector('.microphone-button')"), 'offline published shell');
        await verifyPortraits();
        await navigate('/avatars');
        await verifyPortraits(2);
        await evaluate("document.querySelectorAll('.avatar-option')[0].click()");
        await until(() => evaluate("JSON.parse(localStorage.getItem('lumos.ui-preferences.v1')).avatar === 'Male'"), 'offline male selection');
        await navigate('/');
        await verifyPortraits();
        assert.equal(await evaluate("document.querySelector('.human-portrait').getAttribute('src')"), 'images/avatars/lumos-avatar-male.png');
        await navigate('/settings');
        assert.equal(await evaluate("!!document.querySelector('#language')"), true);
        await verifyPortraits(2);
        await call('Network.emulateNetworkConditions', { offline: false, latency: 0, downloadThroughput: -1, uploadThroughput: -1 });
        verified('published worker caches both approved PNGs; actual offline reload, avatar selection/persistence and Settings portraits verified');
    }

    assert.equal(exceptions.length, 0);
    assert.equal(consoleErrors.length, 0);
    assert.ok([...destinations].filter(url => /^https?:/.test(url)).every(url => url.startsWith(base + '/')));
    assert.ok([...destinations].every(url => !url.includes('/api/') && !url.includes('/agentHub')));
    verified('zero unhandled exceptions or browser console errors; all observed page requests remain local with no backend/API request');
    await writeFile(path.join(artifacts, published ? 'browser-published.json' : 'browser-development.json'),
        JSON.stringify({ browser: version.product, mode: published ? 'published' : 'development', base, evidence, unhandledExceptions: exceptions.length, consoleErrors: consoleErrors.length, observedPageRequests: destinations.size }, null, 2));
} catch (error) {
    console.log('MOBILE BROWSER FAILED ROUTE: ' + activeRoute);
    if (sessionId && socket?.readyState === WebSocket.OPEN) {
        try {
            console.log('MOBILE BROWSER DIAGNOSTIC: ' + JSON.stringify(await evaluate("({controlled:!!navigator.serviceWorker.controller, title:document.title, body:document.body.innerText.slice(0,600), exceptions:" + exceptions.length + "})")));
            await screenshot('verification-failure');
        } catch { /* Diagnostic failure cannot replace the original bounded assertion failure. */ }
    }
    throw error;
} finally {
    if (socket?.readyState === WebSocket.OPEN) {
        try { await call('Browser.close', {}, null); } catch { /* Owned browser may close before acknowledging. */ }
        socket.close();
    }
    for (const item of pending.values()) { clearTimeout(item.timeout); item.reject(new Error('Browser closed')); }
    pending.clear();
    // Never terminate pre-existing Chrome/Cloud/Agent processes. Isolated browser closes through its own CDP connection.
}
