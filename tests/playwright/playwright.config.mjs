import { defineConfig } from '@playwright/test';

export default defineConfig({
    testDir: './tests',
    timeout: 60_000,
    retries: 1,
    workers: 1,          // sequential — single shared local stack
    reporter: [
        ['list'],
        ['html', { open: 'never', outputFolder: '../../artifacts/playwright-report' }],
    ],
    use: {
        baseURL: 'http://127.0.0.1:5180',
        headless: true,
        screenshot: 'only-on-failure',
        video: 'retain-on-failure',
        trace: 'retain-on-failure',
    },
    projects: [
        { name: 'chromium', use: { browserName: 'chromium' } },
    ],
});
