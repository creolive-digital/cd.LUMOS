/**
 * VPS acceptance tests — run via SSH tunnel (local 5140 → VPS 5140).
 * Requires:
 *   - SSH tunnel:  ssh -N -L 5140:127.0.0.1:5140 root@<vps>
 *   - Local Agent: LUMOS_CLOUD_URL=http://127.0.0.1:5140 Lumos.Agent.exe
 *   - Env vars:    LUMOS_OWNER_TOKEN, LUMOS_DEVICE_ID, LUMOS_BROWSER_PASSWORD
 */

import { test, expect, request as apiRequest } from '@playwright/test';

const BASE = 'http://127.0.0.1:5140';
const PASSWORD = process.env.LUMOS_BROWSER_PASSWORD ?? 'Acceptance2026!';
const OWNER_TOKEN = process.env.LUMOS_OWNER_TOKEN;
const DEVICE_ID = process.env.LUMOS_DEVICE_ID ?? 'pc-one';

/** 2-step browser login; returns { sessionCookie, antiforgeryToken }. */
async function browserLogin(ctx) {
    const preAuth = await ctx.get(`${BASE}/api/browser/antiforgery`);
    expect(preAuth.status()).toBe(200);
    const { preAuthToken } = await preAuth.json();

    const login = await ctx.post(`${BASE}/api/browser/login`, {
        headers: { 'X-Pre-Auth-Token': preAuthToken, 'Content-Type': 'application/json' },
        data: { password: PASSWORD },
    });
    expect(login.status()).toBe(200);
    const body = await login.json();
    expect(body.isAuthenticated).toBe(true);
    return { antiforgeryToken: body.antiforgeryToken };
}

// ─── Health ────────────────────────────────────────────────────────────────

test('health/live returns alive', async ({ request }) => {
    const r = await request.get(`${BASE}/health/live`);
    expect(r.status()).toBe(200);
    const j = await r.json();
    expect(j.status).toBe('alive');
});

test('health/ready returns ready', async ({ request }) => {
    const r = await request.get(`${BASE}/health/ready`);
    expect(r.status()).toBe(200);
    const j = await r.json();
    expect(j.status).toBe('ready');
});

test('health/status contains version and providerStatus', async ({ request }) => {
    test.skip(!OWNER_TOKEN, 'LUMOS_OWNER_TOKEN not set');
    const r = await request.get(`${BASE}/health/status`, {
        headers: { Authorization: `Bearer ${OWNER_TOKEN}` },
    });
    expect(r.status()).toBe(200);
    const j = await r.json();
    expect(j).toHaveProperty('version');
    expect(j.providerStatus?.configured).toBe(true);
});

// ─── Browser authentication ─────────────────────────────────────────────────

test('antiforgery endpoint returns a token', async ({ request }) => {
    const r = await request.get(`${BASE}/api/browser/antiforgery`);
    expect(r.status()).toBe(200);
    const j = await r.json();
    expect(typeof j.preAuthToken).toBe('string');
    expect(j.preAuthToken.length).toBeGreaterThan(16);
});

test('login with wrong password returns 401', async ({ request }) => {
    const preAuth = await request.get(`${BASE}/api/browser/antiforgery`);
    const { preAuthToken } = await preAuth.json();
    const r = await request.post(`${BASE}/api/browser/login`, {
        headers: { 'X-Pre-Auth-Token': preAuthToken, 'Content-Type': 'application/json' },
        data: { password: 'wrong-password-xyz' },
    });
    expect(r.status()).toBe(401);
});

test('login without pre-auth token returns 403', async ({ request }) => {
    const r = await request.post(`${BASE}/api/browser/login`, {
        headers: { 'Content-Type': 'application/json' },
        data: { password: PASSWORD },
    });
    expect(r.status()).toBe(403);
});

test('real browser login succeeds and sets session', async ({ request }) => {
    const { antiforgeryToken } = await browserLogin(request);
    expect(typeof antiforgeryToken).toBe('string');

    const session = await request.get(`${BASE}/api/browser/session`);
    expect(session.status()).toBe(200);
    const j = await session.json();
    expect(j.isAuthenticated).toBe(true);
});

// ─── Gemini chat conversation ────────────────────────────────────────────────

test('create conversation and send message — Gemini replies', async ({ request }) => {
    const { antiforgeryToken } = await browserLogin(request);

    const create = await request.post(`${BASE}/api/browser/conversations`, {
        headers: { 'X-XSRF-Token': antiforgeryToken, 'Content-Type': 'application/json' },
        data: {},
    });
    expect(create.status()).toBe(201);
    const created = await create.json();
    expect(created.status).toBe('Succeeded');
    const convId = created.session.conversationId;
    expect(typeof convId).toBe('string');

    const send = await request.post(`${BASE}/api/browser/conversations/${convId}/messages`, {
        headers: { 'X-XSRF-Token': antiforgeryToken, 'Content-Type': 'application/json' },
        data: { text: 'Reply with one word: OK', maxOutputTokens: 10 },
    });
    expect(send.status()).toBe(200);
    const sent = await send.json();
    expect(sent.status).toBe('Succeeded');
    expect(sent.modelRounds).toBe(1);
    expect(Array.isArray(sent.session?.messages)).toBe(true);
    expect(sent.session.messages.length).toBe(2);
    const assistantMsg = sent.session.messages.find(m => m.role === 'Assistant');
    expect(assistantMsg).toBeDefined();
    expect(typeof assistantMsg.content).toBe('string');
    expect(assistantMsg.content.length).toBeGreaterThan(0);
});

// ─── Conversation history persistence ───────────────────────────────────────

test('conversation persists — GET returns messages after send', async ({ request }) => {
    const { antiforgeryToken } = await browserLogin(request);

    const create = await request.post(`${BASE}/api/browser/conversations`, {
        headers: { 'X-XSRF-Token': antiforgeryToken, 'Content-Type': 'application/json' },
        data: {},
    });
    const convId = (await create.json()).session.conversationId;

    await request.post(`${BASE}/api/browser/conversations/${convId}/messages`, {
        headers: { 'X-XSRF-Token': antiforgeryToken, 'Content-Type': 'application/json' },
        data: { text: 'Short reply please', maxOutputTokens: 20 },
    });

    const get = await request.get(`${BASE}/api/browser/conversations/${convId}`);
    expect(get.status()).toBe(200);
    const j = await get.json();
    expect(j.session.messages.length).toBeGreaterThanOrEqual(2);
});

// ─── Connected devices ───────────────────────────────────────────────────────

test('GET /api/agents returns array — 401 without token', async ({ request }) => {
    const r = await request.get(`${BASE}/api/agents`);
    expect(r.status()).toBe(401);
});

test('GET /api/agents shows pc-one connected', async ({ request }) => {
    test.skip(!OWNER_TOKEN, 'LUMOS_OWNER_TOKEN not set');
    const r = await request.get(`${BASE}/api/agents`, {
        headers: { Authorization: `Bearer ${OWNER_TOKEN}` },
    });
    expect(r.status()).toBe(200);
    const agents = await r.json();
    expect(Array.isArray(agents)).toBe(true);
    const device = agents.find(a => (a.deviceId ?? a.DeviceId) === DEVICE_ID);
    expect(device, `${DEVICE_ID} not in agent list: ${JSON.stringify(agents)}`).toBeDefined();
});

// ─── Windows Agent command execution ────────────────────────────────────────

test('system.ping dispatches and completes with Succeeded', async ({ request }) => {
    test.skip(!OWNER_TOKEN, 'LUMOS_OWNER_TOKEN not set');

    const now     = new Date();
    const expires = new Date(now.getTime() + 4 * 60 * 1000);
    const taskId  = crypto.randomUUID();
    const body = {
        taskId,
        protocolVersion: 1,
        targetDeviceId: DEVICE_ID,
        tool: 'system.ping',
        createdAtUtc: now.toISOString(),
        expiresAtUtc: expires.toISOString(),
    };

    const dispatch = await request.post(`${BASE}/api/tasks`, {
        headers: { Authorization: `Bearer ${OWNER_TOKEN}`, 'Content-Type': 'application/json' },
        data: body,
    });
    expect(dispatch.status()).toBe(202);

    const deadline = Date.now() + 15_000;
    let finalStatus = null;
    while (Date.now() < deadline) {
        await new Promise(r => setTimeout(r, 500));
        const snap = await request.get(`${BASE}/api/tasks/${taskId}`, {
            headers: { Authorization: `Bearer ${OWNER_TOKEN}` },
        });
        if (snap.status() === 200) {
            const j = await snap.json();
            const s = (j.status ?? j.Status ?? '').toLowerCase();
            if (['succeeded', 'failed', 'cancelled', 'expired'].includes(s)) {
                finalStatus = s; break;
            }
        }
    }
    expect(finalStatus).toBe('succeeded');
});

// ─── Mobile UI (Blazor WASM boot) ───────────────────────────────────────────

test('/ — Blazor WASM boots from Cloud wwwroot', async ({ page }) => {
    await page.goto('/');
    await expect(page.locator('.startup-splash')).not.toBeAttached({ timeout: 90_000 });
    await expect(page).toHaveTitle(/LUMOS/);
});

test('/ — no Blazor error UI after boot', async ({ page }) => {
    await page.goto('/');
    await expect(page.locator('.startup-splash')).not.toBeAttached({ timeout: 90_000 });
    await expect(page.locator('#blazor-error-ui')).toBeHidden();
});

test('/login — login page renders with password field', async ({ page }) => {
    await page.goto('/login');
    await expect(page.locator('.startup-splash')).not.toBeAttached({ timeout: 90_000 });
    await expect(page.locator('#owner-password')).toBeVisible();
});

test('/chat — sign-in prompt visible when not authenticated', async ({ page }) => {
    await page.goto('/chat');
    await expect(page.locator('.startup-splash')).not.toBeAttached({ timeout: 90_000 });
    await expect(page.getByText('Conversation requires authentication')).toBeVisible();
});

test('no debug controls in chat page', async ({ page }) => {
    await page.goto('/chat');
    await expect(page.locator('.startup-splash')).not.toBeAttached({ timeout: 90_000 });
    // Verify the raw debug controls (Refresh conversations button etc.) are removed
    await expect(page.getByText('Refresh conversations')).not.toBeAttached();
    await expect(page.locator('select[aria-label="Open conversation"]')).not.toBeAttached();
});
