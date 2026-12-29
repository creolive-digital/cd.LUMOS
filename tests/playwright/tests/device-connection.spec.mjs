import { test, expect } from '@playwright/test';

const CLOUD = 'http://127.0.0.1:5140';

test.describe('Device / Agent connection', () => {
    test('GET /api/agents returns an array', async ({ request }) => {
        const ownerToken = process.env.LUMOS_OWNER_TOKEN;
        test.skip(!ownerToken, 'LUMOS_OWNER_TOKEN not set');
        const resp = await request.get(`${CLOUD}/api/agents`, {
            headers: { Authorization: `Bearer ${ownerToken}` },
        });
        expect(resp.status()).toBe(200);
        const agents = await resp.json();
        expect(Array.isArray(agents)).toBe(true);
    });

    test('at least one device is connected', async ({ request }) => {
        const ownerToken = process.env.LUMOS_OWNER_TOKEN;
        test.skip(!ownerToken, 'LUMOS_OWNER_TOKEN not set');
        const resp = await request.get(`${CLOUD}/api/agents`, {
            headers: { Authorization: `Bearer ${ownerToken}` },
        });
        expect(resp.status()).toBe(200);
        const agents = await resp.json();
        expect(agents.length).toBeGreaterThan(0);
    });

    test('connected device has the expected device ID', async ({ request }) => {
        const ownerToken = process.env.LUMOS_OWNER_TOKEN;
        const deviceId   = process.env.LUMOS_DEVICE_ID;
        test.skip(!ownerToken || !deviceId, 'LUMOS_OWNER_TOKEN or LUMOS_DEVICE_ID not set');
        const resp = await request.get(`${CLOUD}/api/agents`, {
            headers: { Authorization: `Bearer ${ownerToken}` },
        });
        expect(resp.status()).toBe(200);
        const agents = await resp.json();
        const found = agents.some(a => (a.deviceId ?? a.DeviceId) === deviceId);
        expect(found, `Device "${deviceId}" not found in agent list: ${JSON.stringify(agents)}`).toBe(true);
    });

    test('GET /api/agents without token returns 401', async ({ request }) => {
        const resp = await request.get(`${CLOUD}/api/agents`);
        expect(resp.status()).toBe(401);
    });

    test('system.ping task dispatches and completes', async ({ request }) => {
        const ownerToken = process.env.LUMOS_OWNER_TOKEN;
        const deviceId   = process.env.LUMOS_DEVICE_ID;
        test.skip(!ownerToken || !deviceId, 'LUMOS_OWNER_TOKEN or LUMOS_DEVICE_ID not set');

        // Build a TaskRequest matching Protocol.cs (JsonUnmappedMemberHandling.Disallow — exact fields only)
        const now     = new Date();
        const expires = new Date(now.getTime() + 4 * 60 * 1000);
        const taskId  = crypto.randomUUID();
        const body = {
            taskId,
            protocolVersion: 1,
            targetDeviceId: deviceId,
            tool: 'system.ping',
            createdAtUtc: now.toISOString(),
            expiresAtUtc: expires.toISOString(),
        };

        const dispatch = await request.post(`${CLOUD}/api/tasks`, {
            headers: {
                Authorization: `Bearer ${ownerToken}`,
                'Content-Type': 'application/json',
            },
            data: body,
        });
        expect(dispatch.status()).toBe(202);

        // Poll for terminal status (up to 10 s); TaskStatus is a string enum
        const deadline = Date.now() + 10_000;
        let finalStatus = null;
        while (Date.now() < deadline) {
            await new Promise(r => setTimeout(r, 500));
            const statusResp = await request.get(`${CLOUD}/api/tasks/${taskId}`, {
                headers: { Authorization: `Bearer ${ownerToken}` },
            });
            if (statusResp.status() === 200) {
                const snapshot = await statusResp.json();
                const s = (snapshot.status ?? snapshot.Status ?? '').toLowerCase();
                if (s === 'succeeded' || s === 'failed' || s === 'cancelled' || s === 'expired') {
                    finalStatus = s;
                    break;
                }
            }
        }
        expect(finalStatus).toBe('succeeded');
    });
});
