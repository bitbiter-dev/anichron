import type { BrowserContext } from '@playwright/test';
import { expectAccessible } from './accessibility';
import { createAccount } from './accounts';
import { expect, test } from './test';
import { homeHeading } from '../src/test/home';

const openTab = (context: BrowserContext) => context.newPage();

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
  await first.getByRole('button', { name: 'Account' }).click();
  await first.getByRole('button', { name: 'Sign out' }).click();
  const loginHeading = { level: 1, name: 'Sign in to access your memories' } as const;
  await expect(first.getByRole('heading', loginHeading)).toBeVisible();
  await expect(second.getByRole('heading', loginHeading)).toBeVisible();
  await second.reload();
  await expect(second.getByRole('heading', loginHeading)).toBeVisible();
});
