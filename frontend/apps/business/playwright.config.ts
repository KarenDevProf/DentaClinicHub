import { defineConfig, devices } from '@playwright/test';

// Smoke test against the running Docker stack (docker compose up -d --build, then seed-dev); see README.
// E2E_BASE_URL: the BFF that serves the app (default http://localhost:5200).
// PLAYWRIGHT_CHROMIUM_PATH: optional Chromium binary when Playwright's own browser is not installed.
const executablePath = process.env.PLAYWRIGHT_CHROMIUM_PATH;

export default defineConfig({
  testDir: './e2e',
  timeout: 60_000,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:5200',
    trace: 'retain-on-failure',
    locale: 'hy-AM',
    timezoneId: 'Asia/Yerevan',
  },
  projects: [
    {
      name: 'chromium',
      testIgnore: /clinicalAcceptance\.spec\.ts/,
      use: { ...devices['Desktop Chrome'], ...(executablePath ? { launchOptions: { executablePath } } : {}) },
    },
    {
      // Phase 4 acceptance signs in as the same receptionist as acceptance.spec.ts (each sign-in resets the OTP), so it
      // runs after the other tests instead of beside them.
      name: 'clinical',
      testMatch: /clinicalAcceptance\.spec\.ts/,
      dependencies: ['chromium'],
      use: { ...devices['Desktop Chrome'], ...(executablePath ? { launchOptions: { executablePath } } : {}) },
    },
  ],
});
