import { mkdtempSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { defineConfig, devices } from '@playwright/test';
import { iphone, phoneScreen, site } from './e2e/site';

const firefoxEnv =
  process.platform === 'darwin'
    ? { ...process.env, CFFIXED_USER_HOME: mkdtempSync(join(tmpdir(), 'firefox-home-')) }
    : undefined;

const floorChrome = process.env.E2E_FLOOR_CHROME;
if (process.env.CI && !floorChrome)
  throw new Error('E2E_FLOOR_CHROME must name the floor Chrome in CI (pnpm floor-chrome).');

const readmeSpecs = 'readme/**';
const floorSpec = /floor\.spec\.ts$/;
const pixel = devices['Pixel 9'];
const chromiumArgs = ['--ignore-certificate-errors'];

export default defineConfig({
  testDir: './e2e',
  testIgnore: readmeSpecs,
  globalSetup: './e2e/global-setup.ts',
  forbidOnly: !!process.env.CI,
  workers: process.env.CI ? 2 : undefined,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: { ...site, trace: 'retain-on-failure' },
  projects: [
    { ...iphone, testIgnore: [readmeSpecs, floorSpec] },
    {
      name: 'chromium-pixel',
      testIgnore: [readmeSpecs, floorSpec],
      use: { ...pixel, launchOptions: { args: chromiumArgs } },
    },
    {
      name: 'firefox-phone',
      testIgnore: [readmeSpecs, floorSpec],
      use: {
        browserName: 'firefox',
        viewport: phoneScreen,
        launchOptions: { env: firefoxEnv },
      },
    },
    ...(floorChrome
      ? [
          {
            name: 'chrome-floor',
            use: {
              ...pixel,
              launchOptions: { executablePath: floorChrome, args: chromiumArgs },
            },
          },
        ]
      : []),
  ],
});
