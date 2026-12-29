import { test, expect } from '@playwright/test';

test.describe('Mobile PWA bootstrap', () => {
    test('Blazor WASM initialises — startup splash is removed', async ({ page }) => {
        await page.goto('/');
        // The startup-splash div in index.html is replaced by Blazor on first render
        await expect(page.locator('.startup-splash')).not.toBeAttached({ timeout: 60_000 });
    });

    test('page title contains LUMOS', async ({ page }) => {
        await page.goto('/');
        await expect(page).toHaveTitle(/LUMOS/, { timeout: 60_000 });
    });

    test('Blazor error UI is not shown after load', async ({ page }) => {
        await page.goto('/');
        await expect(page.locator('.startup-splash')).not.toBeAttached({ timeout: 60_000 });
        await expect(page.locator('#blazor-error-ui')).toBeHidden();
    });

    test('no console errors after Blazor boot', async ({ page }) => {
        const errors = [];
        page.on('console', msg => { if (msg.type() === 'error') errors.push(msg.text()); });
        page.on('pageerror', err => errors.push(err.message));
        await page.goto('/');
        await expect(page.locator('.startup-splash')).not.toBeAttached({ timeout: 60_000 });
        // Allow a brief settle for any late async errors
        await page.waitForTimeout(1500);
        expect(errors.filter(e =>
            !e.includes('service-worker') &&   // SW registration is expected to fail in dev
            !e.includes('manifest')            // manifest fetch may 404 in dev
        )).toHaveLength(0);
    });
});
