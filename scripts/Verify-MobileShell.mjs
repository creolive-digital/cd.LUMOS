// Node.js built-in test runner only. No packages, backend, credentials or live AI.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import vm from 'node:vm';

const root = new URL('../src/Lumos.Mobile/wwwroot/', import.meta.url);
const preferencesSource = await readFile(new URL('js/preferences.js', root), 'utf8');
const workerSource = await readFile(new URL('service-worker.published.js', root), 'utf8');

/** Executes the actual preference interop against an isolated synthetic storage object. */
function preferenceFixture(storage) {
    const context = vm.createContext({ window: { localStorage: storage }, Object });
    vm.runInContext(preferencesSource, context);
    return context.window.lumosPreferences;
}

test('preferences write only the application key; reload reads the exact bounded value', () => {
    const data = new Map();
    const api = preferenceFixture({ getItem: key => data.get(key) ?? null, setItem: (key, value) => data.set(key, value) });
    const value = '{"version":1,"avatar":"Male","language":"English","reducedMotion":true}';
    assert.equal(api.write(value), true);
    assert.deepEqual([...data.keys()], ['lumos.ui-preferences.v1']);
    assert.equal(api.read().value, value);
    assert.equal(api.read().available, true);
    assert.equal(Object.isFrozen(api), true);
});

test('preferences handle missing, excessive and denied storage without exposing exceptions', () => {
    const missing = preferenceFixture({ getItem: () => null });
    assert.equal(missing.read().value, null);
    const excessive = preferenceFixture({ getItem: () => 'x'.repeat(257), setItem: () => assert.fail('oversize write') });
    assert.equal(excessive.read().value, null);
    assert.equal(excessive.write('x'.repeat(257)), false);
    assert.equal(excessive.write({ token: 'synthetic' }), false);
    const denied = preferenceFixture({ getItem() { throw new Error('synthetic'); }, setItem() { throw new Error('synthetic'); } });
    assert.equal(denied.read().available, false);
    assert.equal(denied.write('{}'), false);
});

/** Runs the real published worker with a synthetic build manifest and memory-only Cache API. */
function workerFixture() {
    const listeners = {};
    const requests = [];
    const network = [];
    const deleted = [];
    const cache = new Map();
    const manifest = ['index.html', 'css/app.css', 'js/preferences.js', 'js/register-worker.js', 'manifest.webmanifest',
        'images/lumos-logo.png', '_framework/dotnet.native.wasm', '_framework/blazor.boot.json',
        'api/tasks/result.json', 'auth/response.json', 'appsettings.json', 'conversation.json',
        'service-worker.js', '_framework/debug.pdb', 'https://example.invalid/private.json'];
    const cacheApi = {
        async addAll(items) { requests.push(...items); for (const request of items) cache.set(request.url, new Response('public-static-shell')); },
        async match(request) { return cache.get(typeof request === 'string' ? request : request.url)?.clone(); }
    };
    const context = vm.createContext({
        URL, Request, Response, Set, Promise,
        fetch: async request => { network.push(request); return new Response('network-only'); },
        caches: {
            open: async () => cacheApi,
            keys: async () => ['lumos-shell-old', 'lumos-shell-test-v1', 'unrelated-cache'],
            delete: async key => { deleted.push(key); return true; }
        },
        self: {
            registration: { scope: 'http://127.0.0.1:5181/' },
            assetsManifest: { version: 'test-v1', assets: manifest.map(url => ({ url })) },
            importScripts() {},
            addEventListener: (name, callback) => { listeners[name] = callback; }
        }
    });
    vm.runInContext(workerSource, context);
    return { listeners, requests, cache, network, deleted };
}

/** Awaits one install/activate lifecycle event with no timers or real transport. */
async function lifecycle(worker, name) {
    let completion;
    worker.listeners[name]({ waitUntil: value => { completion = value; } });
    await completion;
}

/** Returns null for excluded requests, proving the worker does not intercept/cache them. */
async function dispatch(worker, path, { method = 'GET', mode = 'cors', headers = {} } = {}) {
    let response = null;
    worker.listeners.fetch({
        request: { url: new URL(path, 'http://127.0.0.1:5181/').href, method, mode, headers: new Headers(headers) },
        respondWith: value => { response = value; }
    });
    return response ? await response : null;
}

test('worker precaches only integrity-listed public assets with omitted credentials', async () => {
    const worker = workerFixture();
    await lifecycle(worker, 'install');
    assert.equal(worker.requests.length, 8);
    for (const request of worker.requests) {
        assert.equal(request.credentials, 'omit');
        assert.equal(new URL(request.url).origin, 'http://127.0.0.1:5181');
        assert.doesNotMatch(request.url, /api\/|auth\/|appsettings|conversation|debug\.pdb|service-worker\.js/);
    }
});

test('worker never intercepts authentication, API, private data, query or cross-origin requests', async () => {
    const worker = workerFixture();
    await lifecycle(worker, 'install');
    for (const path of ['/api/agents', '/api/conversations/123', '/api/tasks/123', '/api/codex/tasks',
        '/auth/callback', '/authentication/login', '/conversation.json', '/appsettings.json',
        '/css/app.css?token=synthetic', '/settings?private=synthetic', 'https://example.invalid/index.html']) {
        assert.equal(await dispatch(worker, path), null, path);
        assert.equal(await dispatch(worker, path, { mode: 'navigate' }), null, path);
    }
    assert.equal(worker.network.length, 0);
});

test('worker excludes all writes and authorization-bearing static or route requests', async () => {
    const worker = workerFixture();
    for (const method of ['POST', 'PUT', 'DELETE', 'PATCH']) assert.equal(await dispatch(worker, '/', { method, mode: 'navigate' }), null);
    for (const path of ['/', '/css/app.css']) assert.equal(await dispatch(worker, path, { mode: 'navigate', headers: { Authorization: 'Bearer synthetic' } }), null);
    assert.equal(worker.requests.length, 0);
});

test('worker serves only known offline routes from static index and never writes runtime responses', async () => {
    const worker = workerFixture();
    await lifecycle(worker, 'install');
    for (const route of ['/', '/onboarding', '/avatars', '/chat', '/devices', '/tasks', '/approvals', '/settings', '/login', '/not-found']) {
        const response = await dispatch(worker, route, { mode: 'navigate' });
        assert.equal(await response.text(), 'public-static-shell');
    }
    assert.equal(await dispatch(worker, '/unknown', { mode: 'navigate' }), null);
    assert.equal(worker.network.length, 0);
    assert.equal(worker.requests.length, 8);
});

test('worker matches exact assets; fallback transport does not add runtime cache entries', async () => {
    const worker = workerFixture();
    await lifecycle(worker, 'install');
    assert.equal(await (await dispatch(worker, '/css/app.css')).text(), 'public-static-shell');
    worker.cache.delete('http://127.0.0.1:5181/css/app.css');
    assert.equal(await (await dispatch(worker, '/css/app.css')).text(), 'network-only');
    assert.equal(worker.network.length, 1);
    assert.equal(worker.requests.length, 8);
});

test('worker invalidation deletes only older LUMOS shell versions', async () => {
    const worker = workerFixture();
    await lifecycle(worker, 'activate');
    assert.deepEqual(worker.deleted, ['lumos-shell-old']);
});

test('development worker has no offline fetch interception', async () => {
    const source = await readFile(new URL('service-worker.js', root), 'utf8');
    assert.doesNotMatch(source, /addEventListener\(['"]fetch/);
    assert.doesNotMatch(source, /caches\./);
});

// ── Voice engine (voice-engine.js) ────────────────────────────────────────────

const voiceEngineSource = await readFile(new URL('js/voice-engine.js', root), 'utf8');

/** Builds a minimal vm context with controllable WebSocket, getUserMedia and AudioWorklet mocks. */
function makeVoiceContext() {
    const sent = [];
    let wsInstance = null;
    let workletOnMessage = null;

    class MockWebSocket {
        constructor() {
            wsInstance = this;
            this.readyState = 0;
            this.binaryType = '';
            this._L = {};
        }
        static get OPEN() { return 1; }
        static get CONNECTING() { return 0; }
        get OPEN() { return 1; }
        get CONNECTING() { return 0; }
        send(data) { sent.push(data); }
        close() { this.readyState = 3; }
        addEventListener(type, fn) { (this._L[type] ??= []).push(fn); }
        removeEventListener(type, fn) { this._L[type] = (this._L[type] ?? []).filter(f => f !== fn); }
        dispatch(type, event = {}) { for (const fn of this._L[type] ?? []) fn(event); }
    }

    class MockAudioContext {
        constructor() {
            this.sampleRate = 48000;
            this.currentTime = 0;
            this.destination = {};
            this.audioWorklet = { addModule: async () => {} };
        }
        createBuffer(ch, len, rate) { const d = new Float32Array(len); return { getChannelData: () => d, duration: len / rate }; }
        createBufferSource() { return { buffer: null, connect() {}, start() {} }; }
        createMediaStreamSource() { return { connect() {} }; }
        close() {}
    }

    class MockAudioWorkletNode {
        constructor() {
            let _h = null;
            this.port = {
                get onmessage() { return _h; },
                set onmessage(fn) { _h = fn; workletOnMessage = fn; }
            };
        }
        disconnect() {}
    }

    const fakeStream = { getTracks() { return [{ stop() {} }]; } };

    const context = vm.createContext({
        window: {},
        setTimeout, clearTimeout,
        WebSocket: MockWebSocket,
        navigator: { mediaDevices: { getUserMedia: async () => fakeStream } },
        AudioContext: MockAudioContext,
        AudioWorkletNode: MockAudioWorkletNode,
    });
    vm.runInContext(voiceEngineSource, context);

    return {
        api: context.window.lumosVoice,
        get ws() { return wsInstance; },
        get workletOnMessage() { return workletOnMessage; },
        sent,
    };
}

/** Runs the full session-setup sequence (open → start-msg → ready → getUserMedia → worklet). */
async function setupSession(fix) {
    const startPromise = fix.api.start('wss://127.0.0.1:5141/api/browser/voice/session', 'Kore', 'en-US', null);
    fix.ws.dispatch('open');
    fix.ws.readyState = 1; // OPEN — required for worklet handler's send guard
    fix.ws.dispatch('message', { data: '{"type":"ready"}' });
    await startPromise;
}

test('lumosVoice is frozen with start stop mute unmute getAudioTime getAmplitudeAt methods', () => {
    const { api } = makeVoiceContext();
    assert.ok(Object.isFrozen(api), 'lumosVoice must be frozen');
    assert.equal(typeof api.start, 'function');
    assert.equal(typeof api.stop, 'function');
    assert.equal(typeof api.mute, 'function');
    assert.equal(typeof api.unmute, 'function');
    // Task03.05: amplitude clock API for avatar jaw animation
    assert.equal(typeof api.getAudioTime, 'function');
    assert.equal(typeof api.getAmplitudeAt, 'function');
    assert.equal(Object.keys(api).length, 6, 'API must expose exactly 6 methods');
});

test('voice engine source enforces security contract and contains no hardcoded credentials', async () => {
    assert.match(voiceEngineSource, /explicit user action/, 'security contract comment required');
    assert.doesNotMatch(voiceEngineSource, /LUMOS_GEMINI_KEY/, 'no API key reference');
    assert.doesNotMatch(voiceEngineSource, /LUMOS_OWNER_TOKEN/, 'no owner token reference');
    assert.doesNotMatch(voiceEngineSource, /localStorage\.setItem/, 'no persistent audio/session storage');
    assert.doesNotMatch(voiceEngineSource, /sessionStorage\./, 'no session storage use');
    assert.doesNotMatch(voiceEngineSource, /getDisplayMedia/, 'no screen capture');
});

test('stop with no active session is harmless', () => {
    const { api } = makeVoiceContext();
    assert.doesNotThrow(() => api.stop());
});

test('start sends typed start message on WebSocket open and resolves after ready', async () => {
    const fix = makeVoiceContext();
    const startPromise = fix.api.start('wss://127.0.0.1:5141/api/browser/voice/session', 'Kore', 'en-US', null);
    fix.ws.dispatch('open');
    fix.ws.readyState = 1;
    fix.ws.dispatch('message', { data: '{"type":"ready"}' });
    await startPromise;

    // First sent message is the protocol start control message.
    const startMsg = JSON.parse(fix.sent[0]);
    assert.equal(startMsg.type, 'start');
    assert.equal(startMsg.voice, 'Kore');
    assert.equal(startMsg.language, 'en-US');
    assert.ok(fix.workletOnMessage, 'AudioWorklet port.onmessage should be assigned after setup');
});

test('worklet 48kHz Float32 chunks are resampled to 16kHz Int16 binary frames', async () => {
    const fix = makeVoiceContext();
    await setupSession(fix);

    // 4096 Float32 samples at 48kHz → ratio 3 → floor(4096/3)=1365 Int16 samples → 2730 bytes.
    const samples = new Float32Array(4096).fill(0.5);
    fix.workletOnMessage({ data: samples });

    const binary = fix.sent.filter(s => typeof s !== 'string');
    assert.equal(binary.length, 1, 'exactly one binary PCM frame expected');
    assert.equal(binary[0].byteLength, 1365 * 2, 'resampled frame must be 2730 bytes (1365 Int16 samples)');
});

test('mute prevents binary PCM frames from being forwarded to WebSocket', async () => {
    const fix = makeVoiceContext();
    await setupSession(fix);

    fix.api.mute();
    fix.workletOnMessage({ data: new Float32Array(4096).fill(0.5) });
    assert.equal(fix.sent.filter(s => typeof s !== 'string').length, 0, 'mute must suppress all binary sends');

    fix.api.unmute();
    fix.workletOnMessage({ data: new Float32Array(4096).fill(0.5) });
    assert.equal(fix.sent.filter(s => typeof s !== 'string').length, 1, 'unmute must re-enable binary sends');
});
