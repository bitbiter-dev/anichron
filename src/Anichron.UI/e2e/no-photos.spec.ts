import { expect, test } from '@playwright/test';
import { expectAccessible } from './accessibility';
import { createAccount, fillInSignIn, type Account } from './accounts';
import { homeHeading } from './home';

const message = 'No photos are set up for you yet.';

let first: Account;
let second: Account;

test.beforeAll(async ({ playwright }, testInfo) => {
  const { baseURL, ignoreHTTPSErrors } = testInfo.project.use;
  const request = await playwright.request.newContext({ baseURL, ignoreHTTPSErrors });
  [first, second] = await Promise.all([
    createAccount(request, { photos: false }),
    createAccount(request, { photos: false }),
  ]);
  await request.dispose();
});

test('Today says no photos are set up, to each user without them', async ({ page }) => {
  await page.goto('/login');
  await fillInSignIn(page, first);
  await expect(page.getByRole('heading', await homeHeading(page))).toBeVisible();
  await expect(page.getByText(message)).toBeVisible();
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expectAccessible(page);

  await page.getByRole('link', { name: 'Settings' }).click();
  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page).toHaveURL('/login');
  await fillInSignIn(page, second);

  await expect(page.getByRole('heading', await homeHeading(page))).toBeVisible();
  await expect(page.getByText(message)).toBeVisible();
});
