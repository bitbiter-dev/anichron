import { join } from 'node:path';
import type { Locator, Page } from '@playwright/test';
import { mediaUser, signInPage } from '../accounts';
import { expect, test, type Capture } from '../test';

const shots = process.env.README_SHOTS;
if (!shots) throw new Error('README_SHOTS names the folder the screenshots go to.');

test.use({ reducedMotion: 'reduce' });

async function loaded(images: Locator) {
  await expect(images.first()).toBeVisible();
  await expect
    .poll(() =>
      images.evaluateAll((all: HTMLImageElement[]) =>
        all.every((image) => image.complete && image.naturalWidth > 0),
      ),
    )
    .toBe(true);
}

async function shoot(capture: Capture, page: Page, name: string, { settle = true } = {}) {
  for (const colorScheme of ['light', 'dark'] as const) {
    await page.emulateMedia({ colorScheme });
    if (settle) await page.waitForFunction(() => document.getAnimations().length === 0);
    await capture(page, { path: join(shots ?? '', `${name}-${colorScheme}.png`) });
  }
}

test('Home, the story viewer and Settings', async ({ page, capture }) => {
  const today = new Date().toISOString().slice(0, 10);
  await signInPage(page, mediaUser);
  await loaded(page.getByRole('main').locator('img'));
  await shoot(capture, page, 'home');

  await page.goto(`/day/${today}`);
  const story = page.getByRole('dialog', { name: /^Flashback from / });
  await loaded(story.locator('img'));
  await expect(story.locator('[data-entrance]')).toHaveCSS('opacity', '1');
  await shoot(capture, page, 'story', { settle: false });

  await page.goto('/settings');
  await expect(page.getByRole('heading', { level: 1, name: 'Settings' })).toBeVisible();
  await shoot(capture, page, 'settings');
});
