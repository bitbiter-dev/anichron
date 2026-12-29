import type { Locator, Page } from '@playwright/test';
import { admin, mediaDay, mediaUser, webSignIn } from './accounts';
import { brokenLabels } from './labels';
import { germanText, startingWith, text } from './locale';
import { today } from './story';
import { stubHiddenInSeptember } from './stub-hidden';
import { expect, test } from './test';

test.use({ timezoneId: 'UTC', serviceWorkers: 'block' });

const half = (length: number) => Math.floor(length / 2);
const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });

async function expectWholeLabels(page: Page, screen: Locator) {
  const { width } = page.viewportSize() ?? { width: 0 };
  await expect.poll(() => brokenLabels(screen, width)).toEqual([]);
}

test.beforeEach(async ({ page }) => {
  const { width, height } = page.viewportSize() ?? { width: 0, height: 0 };
  await page.setViewportSize({ width: half(width), height: half(height) });
  await page.clock.install({ time: today });
});

for (const { locale, t } of [
  { locale: 'en-US', t: text },
  { locale: 'de-DE', t: germanText },
]) {
  test.describe(`at half a phone's width, in ${locale}, no label is clipped or overlaps another`, () => {
    test.use({ locale });

    test.beforeEach(async ({ page }) => {
      await webSignIn(page.request, mediaUser);
    });

    test('on Home', async ({ page }) => {
      await page.goto('/');
      const recent = page.getByRole('list', { name: t('onThisDay.recentDays') });
      await expect(recent.getByRole('link').first()).toBeVisible();
      await expect(page.locator('[aria-busy="true"]')).toHaveCount(0);

      await expectWholeLabels(page, page.locator('body'));
    });

    test('in Settings', async ({ page }) => {
      await page.goto('/settings');
      await expect(
        page.getByRole('link', { name: startingWith(`${t('library.undated')}, `) }),
      ).toBeVisible();

      await expectWholeLabels(page, page.locator('body'));
    });

    test('in Hidden, with selection on too', async ({ page, request }) => {
      await stubHiddenInSeptember(page, request);
      await page.goto('/hidden');
      await expect(button(page, t('select.select'))).toBeVisible();
      await expectWholeLabels(page, page.locator('body'));

      await button(page, t('select.select')).click();
      await page.getByRole('checkbox').first().click();
      await expect(button(page, t('cancel'))).toBeVisible();

      await expectWholeLabels(page, page.locator('body'));
    });

    test('in a story, on a photo and on a burst', async ({ page }) => {
      await page.goto(`/day/${mediaDay}?year=2025`);
      const story = page.getByRole('dialog');
      await button(page, t('viewer.pause')).click();
      await expect(button(page, t('viewer.play'))).toBeVisible();
      await expectWholeLabels(page, story);

      await button(page, t('viewer.next')).click();
      await expect(button(page, t('story.openBurst', { count: 3 }))).toBeVisible();

      await expectWholeLabels(page, story);
    });
  });
}

for (const { zoom, share } of [
  { zoom: '200%', share: 2 },
  { zoom: '150%', share: 1.5 },
]) {
  test(`at a page zoom of ${zoom} the three tabs of an admin fit beside the return button`, async ({
    page,
  }, { project }) => {
    const { width, height } = project.use.viewport ?? { width: 0, height: 0 };
    await page.setViewportSize({
      width: Math.floor(width / share),
      height: Math.floor(height / share),
    });
    await webSignIn(page.request, admin);
    await page.goto('/admin/users/new');
    const bar = page.getByRole('navigation');
    await expect(bar.getByRole('link')).toHaveCount(3);
    await expect(bar.getByRole('button', { name: text('shell.back') })).toBeVisible();

    await expectWholeLabels(page, bar);
  });
}
