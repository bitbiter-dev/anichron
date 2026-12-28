import type { BrowserContext, Page } from '@playwright/test';
import { expectAccessible } from './accessibility';
import {
  changePasswordPage,
  createAccount,
  fillInSignIn,
  mediaUser,
  signInPage,
  signOutPage,
} from './accounts';
import { expect, test } from './test';
import { homeHeading } from '../src/test/home';
import { anyTodayCard, germanText, text } from './locale';
import { today } from './story';

const loginHeading = { level: 1, name: text('login.title') } as const;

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

  await signOutPage(first);
  await expect(first.getByRole('heading', loginHeading)).toBeVisible();
  await expect(second.getByRole('heading', loginHeading)).toBeVisible();
  await second.reload();
  await expect(second.getByRole('heading', loginHeading)).toBeVisible();
});

test('a language chosen in one tab turns the other at once', async ({ context, request }) => {
  const account = await createAccount(request);
  const first = await openTab(context);
  const second = await openTab(context);
  await signInPage(first, account);
  await first.goto('/settings');
  await second.goto('/settings');
  const title = (page: Page, name: string) => page.getByRole('heading', { level: 1, name });
  await expect(title(second, text('settings.title'))).toBeAttached();
  await second.evaluate(() => Object.assign(window, { notReloaded: true }));

  await first.getByRole('combobox', { name: text('settings.language') }).selectOption('de');

  await expect(title(first, germanText('settings.title'))).toBeAttached();
  await expect(title(second, germanText('settings.title'))).toBeAttached();
  expect(await second.evaluate(() => 'notReloaded' in window)).toBe(true);
});

test('signing in in one tab opens Home in the other', async ({ context, request }) => {
  const account = await createAccount(request);
  const first = await openTab(context);
  const second = await openTab(context);
  await second.goto('/login');
  await expect(second.getByRole('heading', loginHeading)).toBeVisible();

  await signInPage(first, account);

  await expect(second.getByRole('heading', homeHeading)).toBeVisible();
});

test('a password changed in one tab leaves the other signed in', async ({ context, request }) => {
  const account = await createAccount(request);
  const first = await openTab(context);
  const second = await openTab(context);
  await signInPage(first, account);
  await second.goto('/settings');
  const settings = second.getByRole('heading', { level: 1, name: text('settings.title') });
  await expect(settings).toBeAttached();
  const renewed = second.waitForResponse(
    (response) => new URL(response.url()).pathname === '/api/v1/auth/refresh',
  );

  await changePasswordPage(first, account, `${account.username} new passphrase`);

  expect((await renewed).status()).toBe(200);
  await expect(settings).toBeAttached();
  await second.reload();
  await expect(settings).toBeAttached();
});

test.describe('on a day with memories', () => {
  test.use({ timezoneId: 'UTC' });

  test('another user signing in in one tab replaces the first in the other', async ({
    context,
    request,
  }) => {
    const other = await createAccount(request, { photos: false });
    await context.clock.install({ time: today });
    const first = await openTab(context);
    const second = await openTab(context);
    const memories = second.getByRole('link', { name: anyTodayCard('15 Jun') });
    await signInPage(first, mediaUser);
    await second.goto('/');
    await expect(memories).toBeVisible();

    await signOutPage(first);
    await expect(first.getByRole('heading', loginHeading)).toBeVisible();
    await fillInSignIn(first, other);

    await expect(second.getByText(text('onThisDay.noPhotos'))).toBeVisible();
    await expect(second.getByRole('heading', homeHeading)).toBeVisible();
    await expect(memories).toHaveCount(0);
  });
});
