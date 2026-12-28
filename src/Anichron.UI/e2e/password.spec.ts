import type { Locator, Page } from '@playwright/test';
import { expectAccessible } from './accessibility';
import { createAccount, fillInSignIn } from './accounts';
import { homeHeading } from '../src/test/home';
import { expect, test } from './test';
import { text } from './locale';

const toast = text('password.changed');

async function submitPasswordChange(page: Page, current: string, next: string) {
  await page.getByLabel(text('password.current'), { exact: true }).fill(current);
  await page.getByLabel(text('password.new'), { exact: true }).fill(next);
  await page.getByLabel(text('password.confirm'), { exact: true }).fill(next);
  await page.getByRole('button', { name: text('password.submit'), exact: true }).click();
}

const offCentre = (message: Locator) =>
  message.evaluate((element) => {
    const range = document.createRange();
    range.selectNodeContents(element);
    const words = range.getBoundingClientRect();
    const card = (element.closest('[role="alertdialog"]') as HTMLElement).getBoundingClientRect();
    return Math.abs(words.left + words.right - card.left - card.right) / 2;
  });

test('a temporary password is changed first, then the requested page opens', async ({
  page,
  request,
}) => {
  const account = await createAccount(request, { keepTemporaryPassword: true });

  await page.goto('/settings');
  await expect(page).toHaveURL('/login?redirect=%2Fsettings');
  await fillInSignIn(page, account);

  await expect(
    page.getByRole('heading', { level: 1, name: text('password.forcedTitle') }),
  ).toBeVisible();
  await expect(page).toHaveURL('/change-password?redirect=%2Fsettings');
  await expectAccessible(page);
  await submitPasswordChange(page, account.password, `${account.username} own passphrase`);

  await expect(page.getByRole('heading', { level: 1, name: text('settings.title') })).toBeVisible();
  await expect(page.getByText(toast)).toBeVisible();
  await expect(page).toHaveURL('/settings');
});

test('a password changed from settings goes home with a toast', async ({ page, request }) => {
  const account = await createAccount(request);
  await page.goto('/login');
  await fillInSignIn(page, account);
  await expect(page.getByRole('heading', homeHeading)).toBeVisible();

  await page.getByRole('link', { name: text('shell.settings') }).click();
  await page.getByRole('button', { name: text('settings.account') }).click();
  await page.getByRole('link', { name: text('settings.changePassword'), exact: true }).click();
  await submitPasswordChange(page, account.password, `${account.username} new passphrase`);

  await expect(page.getByRole('heading', homeHeading)).toBeVisible();
  await expect(page.getByText(toast)).toBeVisible();
  const bar = await page.getByRole('navigation').boundingBox();
  expect(bar).not.toBeNull();
  await expect
    .poll(async () => {
      const shown = await page.getByText(toast).boundingBox();
      return (shown?.y ?? Infinity) + (shown?.height ?? 0);
    })
    .toBeLessThanOrEqual((bar?.y ?? 0) - 12);
  expect(await offCentre(page.getByText(toast))).toBeLessThanOrEqual(1);
  const card = page.getByRole('alertdialog', { name: toast });
  await expect(card.getByRole('button')).toHaveCount(0);
  const pill = await page.getByTestId('tab-pill').boundingBox();
  expect((await card.boundingBox())?.width).toBeGreaterThan(pill?.width ?? Infinity);
  await expect(page).toHaveURL('/');
  await page.goBack();
  await expect(page.getByRole('heading', { level: 1, name: text('settings.title') })).toBeVisible();
});
