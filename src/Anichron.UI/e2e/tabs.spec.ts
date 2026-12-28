import type { BrowserContext } from '@playwright/test';
import { expectAccessible } from './accessibility';
import { createAccount, signInPage } from './accounts';
import { expect, test } from './test';
import { homeHeading } from '../src/test/home';
import { text } from './locale';

const openTab = (context: BrowserContext) => context.newPage();

test('two tabs reload together and both stay signed in, until one signs out', async ({
  context,
  request,
}) => {
  const account = await createAccount(request);
  const first = await openTab(context);
  const second = await openTab(context);

  await signInPage(first, account);
  await second.goto('/');
  await expect(second.getByRole('heading', homeHeading)).toBeVisible();

  await Promise.all([first.reload(), second.reload()]);
  await expect(first.getByRole('heading', homeHeading)).toBeVisible();
  await expect(second.getByRole('heading', homeHeading)).toBeVisible();

  await Promise.all([first.reload(), second.reload()]);
  await expect(first.getByRole('heading', homeHeading)).toBeVisible();
  await expect(second.getByRole('heading', homeHeading)).toBeVisible();
  await expectAccessible(second);

  await first.getByRole('link', { name: text('shell.settings') }).click();
  await first.getByRole('button', { name: text('settings.account') }).click();
  await first.getByRole('button', { name: text('signOut') }).click();
  const loginHeading = { level: 1, name: text('login.title') } as const;
  await expect(first.getByRole('heading', loginHeading)).toBeVisible();
  await expect(second.getByRole('heading', loginHeading)).toBeVisible();
  await second.reload();
  await expect(second.getByRole('heading', loginHeading)).toBeVisible();
});
