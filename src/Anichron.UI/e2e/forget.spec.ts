import { basename } from 'node:path';
import type { APIRequestContext, Page } from '@playwright/test';
import type { components } from '../src/api/generated/v1';
import { expectAccessible } from './accessibility';
import { admin, apiContext, bearer, createUser, forgetUser, signIn, signInPage } from './accounts';
import { finishedWorkItem, requestCrawl, waitForIngestion } from './ingestion';
import { edgesOf, floatingGap, gapBetween, selectionBar, tabPill } from './layout';
import { startingWith, text } from './locale';
import { copyMediaLibrary, deleteFromCopy } from './media-library';
import { expect, test } from './test';

type SoftDeletedAssetsPage = components['schemas']['SoftDeletedAssetsPageDto'];

const deleted = '2025-06-15 kite.jpg';
const kept = '2025-06-13 garden.jpg';

test.describe.configure({ mode: 'serial' });

const ownUser = () => forgetUser(test.info().project.name);

test.beforeAll(async ({ playwright }, testInfo) => {
  testInfo.setTimeout(420_000);
  const user = ownUser();
  const folder = basename(user.rootPath);
  copyMediaLibrary(folder, [deleted, kept]);
  const request = await apiContext({ playwright }, testInfo);
  const { storageConfigId } = await createUser(request, user);
  const token = await signIn(request, admin.username, admin.password);
  await waitForIngestion(request, token, [{ name: user.username, storageConfigId }], {
    requireBurst: false,
  });
  deleteFromCopy(folder, deleted);
  const crawl = await finishedWorkItem(
    request,
    token,
    await requestCrawl(request, token, storageConfigId),
  );
  expect(crawl.status, crawl.error ?? '').toBe('Succeeded');
  await request.dispose();
});

const control = (page: Page, name: string) => page.getByRole('button', { name, exact: true });

async function openRemoved(page: Page) {
  await signInPage(page, ownUser());
  await page.goto('/settings');
  await page.getByRole('link', { name: startingWith(text('library.removed')) }).click();
  await expect(page.getByRole('heading', { level: 1, name: text('removed.title') })).toBeVisible();
}

async function removedCount(request: APIRequestContext) {
  const { username, password } = ownUser();
  const response = await request.get('/api/v1/assets/soft-deleted', {
    headers: bearer(await signIn(request, username, password)),
  });
  if (response.status() !== 200) throw new Error(await response.text());
  return ((await response.json()) as SoftDeletedAssetsPage).items.length;
}

async function selectDeleted(page: Page) {
  await control(page, text('select.select')).click();
  await page.getByRole('checkbox', { name: deleted, exact: true }).click();
  await expect(selectionBar(page)).toBeVisible();
}

test('the selection bar keeps a gap above the bottom bar, whose icons stay inside its pill', async ({
  page,
}) => {
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await openRemoved(page);
  await selectDeleted(page);

  const phone = page.viewportSize() ?? { width: 0, height: 0 };
  for (const screen of [phone, { width: 1280, height: 800 }]) {
    await page.setViewportSize(screen);
    await expect
      .poll(() => gapBetween(selectionBar(page), tabPill(page)))
      .toBeCloseTo(floatingGap, 0);
    const pill = await edgesOf(tabPill(page));
    const icons = await tabPill(page).locator('svg').all();
    expect(icons.length).toBeGreaterThan(0);
    for (const icon of icons) {
      const { left, right, top, bottom } = await edgesOf(icon);
      expect(left).toBeGreaterThan(pill.left);
      expect(right).toBeLessThan(pill.right);
      expect(top).toBeGreaterThan(pill.top);
      expect(bottom).toBeLessThan(pill.bottom);
    }
  }
});

test('a memory whose file is deleted is listed in Removed, and stays gone once forgotten there', async ({
  page,
  request,
}) => {
  await openRemoved(page);
  const row = page.getByRole('main').getByRole('button').filter({ hasText: deleted });
  await expect(row).toContainText(text('removed.reasons.Missing'));
  await expect(page.getByText(kept)).toHaveCount(0);
  await expectAccessible(page);
  await selectDeleted(page);

  await selectionBar(page).click();
  const purged = page.waitForResponse(
    (response) => new URL(response.url()).pathname === '/api/v1/assets/purges',
  );
  await page
    .getByRole('alertdialog', { name: text('removed.confirm.title', { count: 1 }) })
    .getByRole('button', { name: text('removed.confirm.action'), exact: true })
    .click();
  expect((await purged).ok()).toBe(true);

  await expect(page.getByText(text('removed.forgot', { count: 1 }))).toBeVisible();
  await expect(page.getByText(deleted)).toHaveCount(0);
  await expect.poll(() => removedCount(request)).toBe(0);
  await page.reload();
  await expect(page.getByText(text('library.empty'))).toBeVisible();
});
