import type { Page } from '@playwright/test';
import { expect, test } from './test';
import { expectAccessible } from './accessibility';
import { createAccount, disable, failSignInsUntil } from './accounts';
import { homeHeading } from '../src/test/home';

const pageErrors: string[] = [];

test.beforeEach(async ({ page }) => {
  pageErrors.length = 0;
  page.on('pageerror', (error) => pageErrors.push(error.message));
  await page.addInitScript(() => {
    const violations: string[] = [];
    Object.defineProperty(window, 'cspViolations', { value: violations });
    document.addEventListener('securitypolicyviolation', (event) => {
      violations.push(`${event.effectiveDirective} ${event.blockedURI}`);
    });
  });
});

test.afterEach(async ({ page }) => {
  expect(await page.evaluate(() => Reflect.get(window, 'cspViolations') as string[])).toEqual([]);
  expect(pageErrors).toEqual([]);
});

async function signIn(page: Page, usernameOrEmail: string, password: string) {
  await page.goto('/login');
  await page.getByLabel('Username or email').fill(usernameOrEmail);
  await page.getByLabel('Password').fill(password);
  await page.getByRole('button', { name: 'Sign in' }).click();
}

test('a user signs in, lands on the signed-in page and stays signed in across a reload', async ({
  page,
  request,
}) => {
  const account = await createAccount(request);

  await signIn(page, account.username, account.password);

  await expect(page.getByRole('heading', homeHeading)).toBeVisible();
  await expect(page).toHaveURL('/');
  await expectAccessible(page);

  await page.reload();
  await expect(page.getByRole('heading', homeHeading)).toBeVisible();
  await expect(page).toHaveURL('/');
});

test('a signed-out visitor signs in and returns to the requested page', async ({
  page,
  request,
}) => {
  const account = await createAccount(request);

  await page.goto('/?from=link');
  await expect(page).toHaveURL('/login?redirect=%2F%3Ffrom%3Dlink');
  await page.getByLabel('Username or email').fill(account.username);
  await page.getByLabel('Password').fill(account.password);
  await page.getByRole('button', { name: 'Sign in' }).click();

  await expect(page.getByRole('heading', homeHeading)).toBeVisible();
  await expect(page).toHaveURL('/?from=link');
  await page.goto('/login');
  await expect(page).toHaveURL('/');
});

test('a wrong password is refused in the user’s language', async ({ page, request }) => {
  const account = await createAccount(request);

  await signIn(page, account.username, 'not the password');

  await expect(page.getByRole('alert')).toHaveText('The username, email or password is wrong.');
  await expect(page).toHaveURL('/login');
  await expectAccessible(page);
});

test('a disabled account is told to ask the administrator', async ({ page, request }) => {
  const account = await createAccount(request);
  await disable(request, account);

  await signIn(page, account.username, account.password);

  await expect(page.getByRole('alert')).toHaveText(
    'This account is disabled. Ask your administrator to enable it.',
  );
  await expect(page).toHaveURL('/login');
  await expectAccessible(page);
});

for (const kind of ['an account', 'an unknown name'] as const) {
  test(`${kind} says the tries left, then counts down a cooldown`, async ({ page, request }) => {
    const account = await createAccount(request);
    const name = kind === 'an account' ? account.username : `ghost-${account.username}`;
    const warned = await failSignInsUntil(
      request,
      name,
      ({ triesLeft }) => triesLeft !== undefined,
    );

    await signIn(page, name, 'not the password');

    const alert = page.getByRole('alert');
    const submit = page.getByRole('button', { name: 'Sign in' });
    for (let left = (warned.triesLeft ?? 0) - 1; left > 0; left--) {
      await expect(alert).toContainText(
        `${String(left)} ${left === 1 ? 'try' : 'tries'} left before you have to wait.`,
      );
      await submit.click();
    }

    await expect(alert).toContainText('Too many wrong tries with this name.');
    await expect(page.getByText(/You can try again in \d+ seconds\./)).toBeVisible();
    await expect(submit).toBeDisabled();
    await expectAccessible(page);
  });
}

test('the right passphrase in a cooldown is told to wait', async ({ page, request }) => {
  const account = await createAccount(request);
  await failSignInsUntil(request, account.username, ({ code }) => code === 'sign_in_cooldown');

  await signIn(page, account.username, account.password);

  await expect(page.getByRole('alert')).toContainText('Too many wrong tries with this name.');
  await expect(page.getByText(/You can try again in \d+ seconds\./)).toBeVisible();
  await expect(page).toHaveURL('/login');
});
