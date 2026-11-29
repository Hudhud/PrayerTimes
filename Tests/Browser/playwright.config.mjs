import { defineConfig, devices } from '@playwright/test';

const baseURL = process.env.TEST_BASE_URL ?? 'http://127.0.0.1:5218';
const analyticsOffURL = process.env.TEST_ANALYTICS_OFF_URL ?? (process.env.TEST_BASE_URL ? undefined : 'http://127.0.0.1:5219');

function webServer(url, env = {}) {
    return {
        command: `${process.env.TEST_DOTNET ?? 'dotnet'} bin/Release/net10.0/Web.dll`,
        cwd: '../../Web',
        env: { ASPNETCORE_URLS: url, ASPNETCORE_ENVIRONMENT: 'Development', ...env },
        url,
        reuseExistingServer: !process.env.CI,
        timeout: 30000
    };
}

export default defineConfig({
    testDir: '.',
    testMatch: '*.spec.mjs',
    metadata: { analyticsOffURL },
    use: { baseURL },
    projects: [
        {
            name: 'desktop',
            use: {
                ...devices['Desktop Chrome'],
                launchOptions: { executablePath: process.env.CHROMIUM_EXECUTABLE }
            }
        },
        {
            name: 'android',
            use: {
                ...devices['Pixel 7'],
                viewport: { width: 360, height: 800 },
                launchOptions: { executablePath: process.env.CHROMIUM_EXECUTABLE }
            }
        },
        { name: 'iphone', use: { ...devices['iPhone 13 Mini'] } }
    ],
    webServer: [
        !process.env.TEST_BASE_URL && webServer(baseURL, {
            Analytics__Enabled: 'true',
            Analytics__MeasurementId: 'G-TEST000000'
        }),
        analyticsOffURL && !process.env.TEST_ANALYTICS_OFF_URL && webServer(analyticsOffURL)
    ].filter(Boolean)
});
