import { expectAccessible } from './accessibility';
import { apiContext, createAccount, fillInSignIn, type Account } from './accounts';
import { homeHeading } from '../src/test/home';
import { expect, test } from './test';
import { text } from './locale';

const message = text('onThisDay.noPhotos');

let first: Account;
let second: Account;

test.beforeAll(async ({ playwright }, testInfo) => {
  const request = await apiContext({ playwright }, testInfo);
  [first, second] = await Promise.all([
    createAccount(request, { photos: false }),
    createAccount(request, { photos: false }),
  ]);
  await request.dispose();
});

test('Today says no photos are set up, to each user without them', async ({ page }) => {
  await page.goto('/login');
  await fillInSignIn(page, first);
  await expect(page.getByRole('heading', homeHeading)).toBeVisible();
  await expect(page.getByText(message)).toBeVisible();
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expectAccessible(page);

  await page.getByRole('link', { name: text('shell.settings') }).click();
  await page.getByRole('button', { name: text('settings.account') }).click();
  await page.getByRole('button', { name: text('signOut') }).click();
  await expect(page).toHaveURL('/login');
  await fillInSignIn(page, second);

  await expect(page.getByRole('heading', homeHeading)).toBeVisible();
  await expect(page.getByText(message)).toBeVisible();
});
