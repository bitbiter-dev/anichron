import { mkdtempSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { defineConfig, devices, type PlaywrightTestConfig } from '@playwright/test';
import { iphone, phoneScreen, site } from './e2e/site';

const firefoxEnv =
  process.platform === 'darwin'
    ? { ...process.env, CFFIXED_USER_HOME: mkdtempSync(join(tmpdir(), 'firefox-home-')) }
    : undefined;

const engine = process.env.E2E_ENGINE;
const floorChrome = process.env.E2E_FLOOR_CHROME;
if (process.env.CI && (!engine || engine === 'chromium') && !floorChrome)
  throw new Error('E2E_FLOOR_CHROME must name the floor Chrome in CI (pnpm floor-chrome).');

const readmeSpecs = 'readme/**';
const floorSpec = /floor\.spec\.ts$/;
const pixel = devices['Pixel 9'];
const chromiumArgs = ['--ignore-certificate-errors'];

type Project = NonNullable<PlaywrightTestConfig['projects']>[number];

const engineOf = ({ use }: Project) => use?.browserName ?? use?.defaultBrowserType ?? 'chromium';

const allProjects: Project[] = [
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
];
const projects = allProjects.filter((project) => !engine || engineOf(project) === engine);
if (projects.length === 0)
  throw new Error(`No browser project runs on E2E_ENGINE '${engine ?? ''}'.`);

export default defineConfig({
  testDir: './e2e',
  testIgnore: readmeSpecs,
  globalSetup: './e2e/global-setup.ts',
  forbidOnly: !!process.env.CI,
  workers: process.env.CI ? 2 : undefined,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: { ...site, trace: 'retain-on-failure' },
  projects,
});
