import { defineConfig } from '@playwright/test';
import { iphone, phoneScreen, site } from './e2e/site';

export default defineConfig({
  testDir: './e2e/readme',
  globalSetup: './e2e/readme/global-setup.ts',
  workers: 1,
  reporter: 'list',
  use: { ...site, timezoneId: 'UTC' },
  projects: [{ ...iphone, use: { ...iphone.use, viewport: phoneScreen } }],
});
