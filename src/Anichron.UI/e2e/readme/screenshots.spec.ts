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

interface Shot {
  settle?: boolean;
  until?: Locator;
}

async function shoot(
  capture: Capture,
  page: Page,
  name: string,
  { settle = true, until }: Shot = {},
) {
  for (const colorScheme of ['light', 'dark'] as const) {
    await page.emulateMedia({ colorScheme });
    if (settle) await page.waitForFunction(() => document.getAnimations().length === 0);
    const box = await until?.boundingBox();
    const width = page.viewportSize()?.width ?? 0;
    await capture(page, {
      path: join(shots ?? '', `${name}-${colorScheme}.png`),
      clip: box ? { x: 0, y: 0, width, height: box.y + box.height + 24 } : undefined,
    });
  }
}

test('Home, the story viewer and Settings', async ({ page, capture }) => {
  await signInPage(page, mediaUser);
  await loaded(page.getByRole('main').locator('img'));
  await shoot(capture, page, 'home');

  await page.getByRole('main').getByRole('link').first().tap();
  const story = page.getByRole('dialog', { name: /^Flashback from / });
  await loaded(story.locator('img'));
  await expect(story.locator('[data-entrance]')).toHaveCSS('opacity', '1');
  await shoot(capture, page, 'story', { settle: false });

  for (let hidden = 0; hidden < 3; hidden++) {
    const saved = page.waitForResponse(
      (response) => response.request().method() !== 'GET' && response.url().includes('/api/v1/'),
    );
    await story.getByRole('button', { name: 'Hide' }).tap();
    expect((await saved).ok()).toBe(true);
  }

  await page.goto('/settings');
  await expect(page.getByRole('link', { name: 'Hidden, 3' })).toBeVisible();
  await expect(page.getByRole('link', { name: /^Undated, \d/ })).toBeVisible();
  await loaded(page.getByRole('main').locator('img'));
  await shoot(capture, page, 'settings', {
    until: page.getByRole('region', { name: 'Appearance' }),
  });
});
