import { test, expect } from '@playwright/test';

const CLOUD = 'http://127.0.0.1:5140';

test.describe('Cloud health endpoints', () => {
    test('GET /health/live returns alive', async ({ request }) => {
        const resp = await request.get(`${CLOUD}/health/live`);
        expect(resp.status()).toBe(200);
        const body = await resp.json();
        expect(body.status).toBe('alive');
    });

    test('GET /health/ready returns ready', async ({ request }) => {
        const resp = await request.get(`${CLOUD}/health/ready`);
        expect(resp.status()).toBe(200);
        const body = await resp.json();
        expect(body.status).toBe('ready');
    });

    test('GET /health/status with owner token returns component details', async ({ request }) => {
        const ownerToken = process.env.LUMOS_OWNER_TOKEN;
        test.skip(!ownerToken, 'LUMOS_OWNER_TOKEN not set');
        const resp = await request.get(`${CLOUD}/health/status`, {
            headers: { Authorization: `Bearer ${ownerToken}` },
        });
        expect(resp.status()).toBe(200);
        const body = await resp.json();
        expect(body).toHaveProperty('version');
        expect(body).toHaveProperty('providerStatus');
        expect(body).toHaveProperty('activeAgents');
    });

    test('GET /health/status without token returns 401', async ({ request }) => {
        const resp = await request.get(`${CLOUD}/health/status`);
        expect(resp.status()).toBe(401);
    });

    test('GET /health/db with owner token responds', async ({ request }) => {
        const ownerToken = process.env.LUMOS_OWNER_TOKEN;
        test.skip(!ownerToken, 'LUMOS_OWNER_TOKEN not set');
        const resp = await request.get(`${CLOUD}/health/db`, {
            headers: { Authorization: `Bearer ${ownerToken}` },
        });
        // 200 (skipped when no persistence) or 503 (db probe failed) are both acceptable
        expect([200, 503]).toContain(resp.status());
    });
});
