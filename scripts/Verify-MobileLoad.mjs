/**
 * Verify-MobileLoad.mjs — headless Chrome diagnostic for the LUMOS mobile PWA.
 * Navigates to http://127.0.0.1:5140/ and asserts that Blazor WASM initialises
 * (splash screen removed) within 60 s. Reports console errors and failed requests.
 *
 * Usage (tunnel must already be running on 127.0.0.1:5140):
 *   node scripts/Verify-MobileLoad.mjs
 */
import { spawn } from 'node:child_process';
import { mkdir, mkdtemp, readFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const BASE       = 'http://127.0.0.1:5140';
const repository = fileURLToPath(new URL('../', import.meta.url));
const tmpDir     = path.join(repository, 'artifacts/mobile-load-diag');
await mkdir(tmpDir, { recursive: true });
const profile    = await mkdtemp(path.join(tmpDir, 'profile-'));

const CHROME_EXE = 'C:/Program Files/Google/Chrome/Application/chrome.exe';

const chrome = spawn(CHROME_EXE, [
    '--headless=new', '--remote-debugging-port=0', '--remote-debugging-address=127.0.0.1',
    '--user-data-dir=' + profile, '--no-first-run', '--no-default-browser-check',
    '--disable-extensions', '--disable-background-networking', 'about:blank',
], { windowsHide: true, stdio: 'ignore' });
chrome.on('error', e => { console.error('Chrome launch failed:', e.message); process.exit(1); });

/** Bounded polling — time alone never constitutes success. */
async function until(check, label, timeoutMs = 30000) {
    const end = Date.now() + timeoutMs;
    while (Date.now() < end) {
        try { if (await check()) return; } catch {}
        await new Promise(r => setTimeout(r, 200));
    }
    throw new Error('Timed out waiting for: ' + label);
}

// Wait for DevToolsActivePort file (port\npath)
let debug;
await until(async () => {
    try {
        const text = (await readFile(path.join(profile, 'DevToolsActivePort'), 'utf8')).trim().split(/\r?\n/);
        if (text.length === 2) { debug = text; return true; }
    } catch {}
    return false;
}, 'Chrome DevToolsActivePort', 15000);

const wsUrl = `ws://127.0.0.1:${debug[0]}${debug[1]}`;
console.log('Chrome DevTools:', wsUrl);

let socket = new WebSocket(wsUrl);
await new Promise((resolve, reject) => { socket.onopen = resolve; socket.onerror = () => reject(new Error('WebSocket connection failed')); });

const pending = new Map();
let nextId = 0;
let sessionId;
const consoleErrors = [];
const failedRequests = [];

socket.onmessage = event => {
    const msg = JSON.parse(event.data);
    if (msg.id && pending.has(msg.id)) {
        const { resolve, reject, timer } = pending.get(msg.id);
        pending.delete(msg.id);
        clearTimeout(timer);
        msg.error ? reject(new Error(msg.error.message)) : resolve(msg.result);
    }
    if (msg.method === 'Runtime.exceptionThrown') {
        const ex = msg.params?.exceptionDetails?.exception?.description
                ?? msg.params?.exceptionDetails?.text ?? 'unknown';
        consoleErrors.push('EXCEPTION: ' + ex);
        console.error('[exception]', ex);
    }
    if (msg.method === 'Log.entryAdded' && msg.params?.entry?.level === 'error') {
        consoleErrors.push(msg.params.entry.text);
        console.error('[log error]', msg.params.entry.text);
    }
    if (msg.method === 'Network.loadingFailed') {
        const r = `${msg.params?.errorText ?? '?'} — ${msg.params?.type ?? '?'}`;
        failedRequests.push(r);
    }
};

function cdp(method, params = {}, sid = sessionId) {
    return new Promise((resolve, reject) => {
        const id = ++nextId;
        const timer = setTimeout(() => { pending.delete(id); reject(new Error('CDP timeout: ' + method)); }, 15000);
        pending.set(id, { resolve, reject, timer });
        socket.send(JSON.stringify({ id, method, params, ...(sid != null ? { sessionId: sid } : {}) }));
    });
}

// Get the first page target and attach
const { targetInfos } = await cdp('Target.getTargets', {}, null);
const target = targetInfos.find(t => t.type === 'page');
const { sessionId: sid } = await cdp('Target.attachToTarget', { targetId: target.targetId, flatten: true }, null);
sessionId = sid;

await cdp('Runtime.enable');
await cdp('Network.enable');
await cdp('Page.enable');
await cdp('Log.enable');

console.log(`\nNavigating to ${BASE}/`);
await cdp('Page.navigate', { url: BASE + '/' });

// Wait for Blazor to remove the startup-splash (replaces #app content on first render)
await until(async () => {
    const r = await cdp('Runtime.evaluate', {
        expression: `document.querySelector('.startup-splash') === null`,
        returnByValue: true, awaitPromise: false
    });
    return r.result?.value === true;
}, 'Blazor removes startup-splash', 60000);

console.log('PASS: Blazor initialised — splash screen removed');

// Final URL and title
const { result: urlR }   = await cdp('Runtime.evaluate', { expression: 'location.href',   returnByValue: true });
const { result: titleR } = await cdp('Runtime.evaluate', { expression: 'document.title',  returnByValue: true });
const { result: appR }   = await cdp('Runtime.evaluate', { expression: `document.getElementById('app')?.className ?? ''`, returnByValue: true });
console.log('Final URL:  ', urlR.value);
console.log('Page title: ', titleR.value);
console.log('#app class: ', appR.value);

// Collect late errors
await new Promise(r => setTimeout(r, 1500));

if (consoleErrors.length) {
    console.warn('\nConsole / exception errors:');
    consoleErrors.forEach(e => console.warn(' •', e));
} else {
    console.log('PASS: No console errors');
}

if (failedRequests.length) {
    console.warn('\nFailed network requests:');
    failedRequests.forEach(r => console.warn(' •', r));
} else {
    console.log('PASS: No failed network requests');
}

socket.close();
chrome.kill();
console.log('\nResult: OK');
