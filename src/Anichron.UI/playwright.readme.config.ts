import { defineConfig, devices } from '@playwright/test';

export default defineConfig({
  testDir: './e2e/readme',
  globalSetup: './e2e/readme/global-setup.ts',
  workers: 1,
  reporter: 'list',
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'https://localhost:8443',
    ignoreHTTPSErrors: true,
    timezoneId: 'UTC',
  },
  projects: [
    {
      name: 'webkit-iphone',
      use: { ...devices['iPhone 16'], viewport: { width: 393, height: 852 } },
    },
  ],
});
