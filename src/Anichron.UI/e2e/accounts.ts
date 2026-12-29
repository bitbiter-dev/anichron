import { randomUUID } from 'node:crypto';
import type { components } from '../src/api/generated/v1';
import {
  expect,
  type APIRequestContext,
  type Browser,
  type Page,
  type PlaywrightWorkerArgs,
  type TestInfo,
} from '@playwright/test';
import { homeHeading } from '../src/test/home';
import { text } from './locale';

export const admin = { username: 'admin', password: 'end-to-end admin passphrase' };
export const mediaUser = {
  username: 'mira',
  password: 'mira end-to-end passphrase',
  rootPath: '/data/originals/mira',
};

export const mediaDay = '2026-06-15';

export const hideUser = (project: string) => ({
  username: `hide-${project}`,
  password: `hide-${project} end-to-end passphrase`,
  rootPath: `/data/originals/run/${project}`,
});

export const forgetUser = (project: string) => ({
  username: `forget-${project}`,
  password: `forget-${project} end-to-end passphrase`,
  rootPath: `/data/originals/run/forget-${project}`,
});

export interface Account {
  id: string;
  username: string;
  password: string;
  storageConfigId?: string;
}

type StorageConfig = components['schemas']['StorageConfigDto'];

export type Credentials = Pick<Account, 'username' | 'password'>;

export function apiContext(
  { playwright }: Pick<PlaywrightWorkerArgs, 'playwright'>,
  testInfo: TestInfo,
) {
  const { baseURL, ignoreHTTPSErrors } = testInfo.project.use;
  return playwright.request.newContext({ baseURL, ignoreHTTPSErrors });
}

export const bearer = (token: string) => ({ Authorization: `Bearer ${token}` });

export async function session(
  request: APIRequestContext,
  usernameOrEmail: string,
  password: string,
) {
  const response = await request.post('/api/v1/auth/login/mobile', {
    data: { usernameOrEmail, password },
  });
  expect(response.status(), await response.text()).toBe(200);
  return (await response.json()) as components['schemas']['SessionResponse'];
}

export async function signIn(
  request: APIRequestContext,
  usernameOrEmail: string,
  password: string,
) {
  return (await session(request, usernameOrEmail, password)).accessToken;
}

export async function webSignIn(request: APIRequestContext, { username, password }: Credentials) {
  const response = await request.post('/api/v1/auth/login', {
    data: { usernameOrEmail: username, password },
  });
  expect(response.status(), await response.text()).toBe(200);
}

export async function assetsOfDay(request: APIRequestContext, token: string) {
  const day = await request.get('/api/v1/flashbacks/on-this-day', {
    headers: bearer(token),
    params: { date: mediaDay },
  });
  expect(day.status(), await day.text()).toBe(200);
  return ((await day.json()) as components['schemas']['OnThisDayDto']).years.flatMap(
    (year) => year.assets,
  );
}

export async function fillInSignIn(page: Page, { username, password }: Credentials) {
  await page.getByLabel(text('login.usernameOrEmail')).fill(username);
  await page.getByLabel(text('login.password')).fill(password);
  await page.getByRole('button', { name: text('login.submit') }).click();
}

export async function signInPage(page: Page, credentials: Credentials) {
  await page.goto('/login');
  await fillInSignIn(page, credentials);
  await expect(page.getByRole('heading', homeHeading)).toBeVisible();
}

export async function inAnotherBrowser(browser: Browser, look: (page: Page) => Promise<void>) {
  const context = await browser.newContext();
  try {
    await look(await context.newPage());
  } finally {
    await context.close();
  }
}

export async function submitPasswordChange(page: Page, current: string, next: string) {
  await page.getByLabel(text('password.current'), { exact: true }).fill(current);
  await page.getByLabel(text('password.new'), { exact: true }).fill(next);
  await page.getByLabel(text('password.confirm'), { exact: true }).fill(next);
  await page.getByRole('button', { name: text('password.submit'), exact: true }).click();
}

async function openAccount(page: Page) {
  await page.getByRole('link', { name: text('shell.settings') }).click();
  await page.getByRole('button', { name: text('settings.account') }).click();
}

export const loginHeading = { level: 1, name: text('login.title') } as const;

export const sessionRenewed = (page: Page) =>
  page.waitForResponse((response) => new URL(response.url()).pathname === '/api/v1/auth/refresh');

export async function signOutPage(page: Page) {
  await openAccount(page);
  await page.getByRole('button', { name: text('signOut') }).click();
}

export async function changePasswordPage(page: Page, account: Account, next: string) {
  await openAccount(page);
  await page.getByRole('link', { name: text('settings.changePassword'), exact: true }).click();
  await submitPasswordChange(page, account.password, next);
  await expect(page.getByRole('heading', homeHeading)).toBeVisible();
}

export async function changePassword(
  request: APIRequestContext,
  token: string,
  currentPassword: string,
  newPassword: string,
) {
  const response = await request.post('/api/v1/users/me/password', {
    headers: bearer(token),
    data: { currentPassword, newPassword },
  });
  expect(response.status(), await response.text()).toBe(200);
}

export async function createAccount(
  request: APIRequestContext,
  { photos = true, keepTemporaryPassword = false } = {},
): Promise<Account> {
  const adminToken = await signIn(request, admin.username, admin.password);
  const username = `user-${randomUUID().slice(0, 8)}`;
  const { id, temporaryPassword } = await addUser(request, adminToken, username);
  const storageConfigId = photos
    ? await addStorageConfig(request, adminToken, id, `/data/originals/${username}`)
    : undefined;
  if (keepTemporaryPassword) return { id, username, password: temporaryPassword, storageConfigId };
  const password = `${username} passphrase`;
  await replaceTemporaryPassword(request, username, temporaryPassword, password);
  return { id, username, password, storageConfigId };
}

export async function createUser(
  request: APIRequestContext,
  { username, password, rootPath }: Credentials & { rootPath: string },
) {
  const adminToken = await signIn(request, admin.username, admin.password);
  const { id, temporaryPassword } = await addUser(request, adminToken, username);
  const storageConfigId = await addStorageConfig(request, adminToken, id, rootPath);
  await replaceTemporaryPassword(request, username, temporaryPassword, password);
  return { id, storageConfigId };
}

async function addUser(request: APIRequestContext, adminToken: string, username: string) {
  const created = await request.post('/api/v1/users', {
    headers: bearer(adminToken),
    data: { username, email: `${username}@example.com` },
  });
  expect(created.status(), await created.text()).toBe(201);
  return (await created.json()) as { id: string; temporaryPassword: string };
}

async function addStorageConfig(
  request: APIRequestContext,
  adminToken: string,
  userId: string,
  rootPath: string,
) {
  const storage = await request.post('/api/v1/admin/storage-configs', {
    headers: bearer(adminToken),
    data: { userId, rootPath },
  });
  expect(storage.status(), await storage.text()).toBe(201);
  return ((await storage.json()) as StorageConfig).id;
}

async function replaceTemporaryPassword(
  request: APIRequestContext,
  username: string,
  temporaryPassword: string,
  password: string,
) {
  const token = await signIn(request, username, temporaryPassword);
  await changePassword(request, token, temporaryPassword, password);
}

export async function setAccess(
  request: APIRequestContext,
  account: Account,
  access: { isAdmin?: boolean; isDisabled?: boolean },
) {
  const adminToken = await signIn(request, admin.username, admin.password);
  const response = await request.patch(`/api/v1/users/${account.id}`, {
    headers: bearer(adminToken),
    data: { isAdmin: null, isDisabled: null, ...access },
  });
  expect(response.status(), await response.text()).toBe(200);
}

export interface SignInRefusal {
  code: string;
  triesLeft?: number;
}

export async function failSignInsUntil(
  request: APIRequestContext,
  usernameOrEmail: string,
  done: (refusal: SignInRefusal) => boolean,
) {
  const mostTries = 100;
  for (let attempt = 0; attempt < mostTries; attempt++) {
    const response = await request.post('/api/v1/auth/login/mobile', {
      data: { usernameOrEmail, password: 'not the password' },
    });
    expect(response.ok()).toBe(false);
    const refusal = (await response.json()) as SignInRefusal;
    if (done(refusal)) return refusal;
  }
  throw new Error(`Sign-in for ${usernameOrEmail} was never refused as expected.`);
}

export const pause = (seconds: number) =>
  new Promise((resolve) => setTimeout(resolve, seconds * 1000));
