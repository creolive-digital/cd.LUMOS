import { defineConfig } from '@playwright/test';
export default defineConfig({
    testDir: './tests',
    testMatch: 'vps-acceptance.spec.mjs',
    timeout: 90_000,
    retries: 1,
    workers: 1,
    reporter: [['list'], ['html', { open: 'never', outputFolder: '../../artifacts/playwright-vps-report' }]],
    use: {
        baseURL: 'http://127.0.0.1:5140',
        headless: true,
        screenshot: 'only-on-failure',
        video: 'retain-on-failure',
        trace: 'retain-on-failure',
    },
    projects: [{ name: 'chromium', use: { browserName: 'chromium' } }],
});
