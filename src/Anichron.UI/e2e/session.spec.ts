import type { Page } from '@playwright/test';
import {
  changePasswordPage,
  createAccount,
  inAnotherBrowser,
  setAccess,
  signInPage,
} from './accounts';
import { homeHeading } from '../src/test/home';
import { text } from './locale';
import { expect, test } from './test';

const loginHeading = { level: 1, name: text('login.title') } as const;
const adminTab = (page: Page) =>
  page.getByRole('navigation').getByRole('link', { name: text('shell.admin') });

test.beforeEach(async ({ page }) => {
  await page.clock.install();
});

async function untilTheSessionRenews(page: Page) {
  const renewed = page.waitForResponse(
    (response) => new URL(response.url()).pathname === '/api/v1/auth/refresh',
  );
  await page.clock.fastForward('14:00');
  return (await renewed).status();
}

test('a password changed in another browser ends this session and keeps that one', async ({
  page,
  request,
  browser,
}) => {
  const account = await createAccount(request);
  await signInPage(page, account);

  await inAnotherBrowser(browser, async (other) => {
    await signInPage(other, account);
    await changePasswordPage(other, account, `${account.username} new passphrase`);

    expect(await untilTheSessionRenews(page)).toBe(401);
    await expect(page.getByRole('heading', loginHeading)).toBeVisible();

    await other.reload();
    await expect(other.getByRole('heading', homeHeading)).toBeVisible();
  });
});

test('an account disabled elsewhere is signed out here', async ({ page, request }) => {
  const account = await createAccount(request);
  await signInPage(page, account);

  await setAccess(request, account, { isDisabled: true });

  expect(await untilTheSessionRenews(page)).toBe(401);
  await expect(page.getByRole('heading', loginHeading)).toBeVisible();
});

test('an admin made a user elsewhere loses Admin and its screens here', async ({
  page,
  request,
}) => {
  const account = await createAccount(request);
  await setAccess(request, account, { isAdmin: true });
  await signInPage(page, account);
  await page.goto('/admin/work-items');
  await expect(adminTab(page)).toBeVisible();
  await expect(
    page.getByRole('region', { name: text('workItems.schedules.title') }).getByRole('list'),
  ).toBeVisible();

  await setAccess(request, account, { isAdmin: false });

  expect(await untilTheSessionRenews(page)).toBe(200);
  await expect(adminTab(page)).toHaveCount(0);
  const notFound = page.getByRole('heading', { name: text('notFound.title') });
  await expect(notFound).toBeVisible();
  await page.goto('/admin');
  await expect(notFound).toBeVisible();
});
