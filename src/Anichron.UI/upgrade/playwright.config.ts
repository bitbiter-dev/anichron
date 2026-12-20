import { defineConfig } from '@playwright/test';
import { requiredVariable } from './manifest';

export default defineConfig({
  testDir: '.',
  outputDir: '../test-results/upgrade',
  forbidOnly: true,
  retries: 0,
  workers: 1,
  timeout: 600_000,
  reporter: 'list',
  use: { baseURL: requiredVariable('UPGRADE_BASE_URL'), ignoreHTTPSErrors: true },
  projects: [
    { name: 'seed', testMatch: 'seed.ts' },
    { name: 'read-back', testMatch: 'read-back.ts' },
  ],
});
