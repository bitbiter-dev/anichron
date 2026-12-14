import type { BrowserContext, Page } from '@playwright/test';
import { expect, test } from './test';
import { expectAccessible } from './accessibility';
import { createAccount } from './accounts';
import { homeHeading } from '../src/test/home';

const pageErrors: string[] = [];
const pages: Page[] = [];

async function openTab(context: BrowserContext) {
  const page = await context.newPage();
  page.on('pageerror', (error) => pageErrors.push(error.message));
  await page.addInitScript(() => {
    const violations: string[] = [];
    Object.defineProperty(window, 'cspViolations', { value: violations });
    document.addEventListener('securitypolicyviolation', (event) => {
      violations.push(`${event.effectiveDirective} ${event.blockedURI}`);
    });
  });
  pages.push(page);
  return page;
}

test.beforeEach(() => {
  pageErrors.length = 0;
  pages.length = 0;
});

test.afterEach(async () => {
  for (const page of pages)
    expect(await page.evaluate(() => Reflect.get(window, 'cspViolations') as string[])).toEqual([]);
  expect(pageErrors).toEqual([]);
});

test('two tabs reload together and both stay signed in, until one signs out', async ({
  context,
  request,
}) => {
  const account = await createAccount(request);
  const first = await openTab(context);
  const second = await openTab(context);

  await first.goto('/login');
  await first.getByLabel('Username or email').fill(account.username);
  await first.getByLabel('Password').fill(account.password);
  await first.getByRole('button', { name: 'Sign in' }).click();
  await expect(first.getByRole('heading', homeHeading)).toBeVisible();
  await second.goto('/');
  await expect(second.getByRole('heading', homeHeading)).toBeVisible();

  await Promise.all([first.reload(), second.reload()]);
  await expect(first.getByRole('heading', homeHeading)).toBeVisible();
  await expect(second.getByRole('heading', homeHeading)).toBeVisible();

  await Promise.all([first.reload(), second.reload()]);
  await expect(first.getByRole('heading', homeHeading)).toBeVisible();
  await expect(second.getByRole('heading', homeHeading)).toBeVisible();
  await expectAccessible(second);

  await first.getByRole('link', { name: 'Settings' }).click();
  await first.getByRole('button', { name: 'Sign out' }).click();
  const loginHeading = { level: 1, name: 'Sign in to access your memories' } as const;
  await expect(first.getByRole('heading', loginHeading)).toBeVisible();
  await expect(second.getByRole('heading', loginHeading)).toBeVisible();
  await second.reload();
  await expect(second.getByRole('heading', loginHeading)).toBeVisible();
});
