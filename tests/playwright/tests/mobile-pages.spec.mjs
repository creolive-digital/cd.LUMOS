import { test, expect } from '@playwright/test';

/** Wait for Blazor to remove the initial splash screen. */
async function waitForBlazor(page) {
    await expect(page.locator('.startup-splash')).not.toBeAttached({ timeout: 60_000 });
}

test.describe('Mobile page navigation', () => {
    test('/ — home page renders with hero heading', async ({ page }) => {
        await page.goto('/');
        await waitForBlazor(page);
        await expect(page.locator('h1')).toContainText('Your world');
    });

    test('/ — primary navigation bar is present', async ({ page }) => {
        await page.goto('/');
        await waitForBlazor(page);
        await expect(page.locator('nav.primary-navigation')).toBeVisible();
    });

    test('/ — avatar portrait section is visible', async ({ page }) => {
        await page.goto('/');
        await waitForBlazor(page);
        await expect(page.locator('section.assistant-panel')).toBeVisible();
    });

    test('/onboarding — onboarding page renders', async ({ page }) => {
        await page.goto('/onboarding');
        await waitForBlazor(page);
        await expect(page.locator('h1')).toContainText('familiar presence');
    });

    test('/chat — sign-in prompt visible when not authenticated', async ({ page }) => {
        await page.goto('/chat');
        await waitForBlazor(page);
        await expect(page.getByText('Conversation requires authentication')).toBeVisible();
    });

    test('/chat — sign-in link is present', async ({ page }) => {
        await page.goto('/chat');
        await waitForBlazor(page);
        // Multiple /login links can exist (EmptyState button + footer); first() avoids strict-mode violation
        await expect(page.locator('a[href="/login"]').first()).toBeVisible();
    });

    test('/login — login heading and password field render', async ({ page }) => {
        await page.goto('/login');
        await waitForBlazor(page);
        await expect(page.locator('h1')).toContainText('Your space stays yours');
        await expect(page.locator('#owner-password')).toBeVisible();
    });

    test('/avatars — avatar selection page renders', async ({ page }) => {
        await page.goto('/avatars');
        await waitForBlazor(page);
        await expect(page.locator('h1')).toContainText('Meet your LUMOS');
    });

    test('/settings — settings page renders without crashing', async ({ page }) => {
        await page.goto('/settings');
        await waitForBlazor(page);
        // Settings is an authenticated page but should still render the shell
        await expect(page.locator('body')).toBeVisible();
    });

    test('/devices — devices page renders without crashing', async ({ page }) => {
        await page.goto('/devices');
        await waitForBlazor(page);
        await expect(page.locator('body')).toBeVisible();
    });

    test('navigation link to /chat is in the nav bar', async ({ page }) => {
        await page.goto('/');
        await waitForBlazor(page);
        await expect(page.locator('nav.primary-navigation a[href="/chat"]')).toBeVisible();
    });

    test('navigation link to /settings is in the nav bar', async ({ page }) => {
        await page.goto('/');
        await waitForBlazor(page);
        await expect(page.locator('nav.primary-navigation a[href="/settings"]')).toBeVisible();
    });

    test('clicking Chat nav link navigates to /chat', async ({ page }) => {
        await page.goto('/');
        await waitForBlazor(page);
        await page.locator('nav.primary-navigation a[href="/chat"]').click();
        await expect(page).toHaveURL(/\/chat/);
        await expect(page.getByText('Conversation requires authentication')).toBeVisible();
    });
});
