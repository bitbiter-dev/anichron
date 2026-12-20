import { expect, test, type APIRequestContext } from '@playwright/test';
import { readManifest, type UpgradeManifest } from './manifest';

interface Session {
  accessToken: string;
  user: { id: string; isAdmin: boolean };
}
interface StorageConfig {
  id: string;
  ownerId: string;
  rootPath: string;
  assetCount: number;
}
interface OnThisDay {
  years: { assets: { id: string; interaction: { liked: boolean; starred: boolean } }[] }[];
}
interface HiddenPage {
  items: { asset: { id: string } }[];
  next: string | null;
}
type User = UpgradeManifest['users'][number];
type Entry = UpgradeManifest['interactions'][number];

let manifest: UpgradeManifest;
const bearer = (token: string) => ({ Authorization: `Bearer ${token}` });

async function signIn(request: APIRequestContext, { username, password }: User) {
  const response = await request.post('/api/v1/auth/login/mobile', {
    data: { usernameOrEmail: username, password },
  });
  expect(response.status(), `${username} signs in: ${await response.text()}`).toBe(200);
  return (await response.json()) as Session;
}

async function get<T>(request: APIRequestContext, token: string, url: string, params = {}) {
  const response = await request.get(url, { headers: bearer(token), params });
  expect(response.status(), `${url}: ${await response.text()}`).toBe(200);
  return (await response.json()) as T;
}

async function adminToken(request: APIRequestContext) {
  for (const user of manifest.users) {
    const session = await signIn(request, user);
    if (session.user.isAdmin) return session.accessToken;
  }
  throw new Error('No user in the manifest is an admin.');
}

function userOf({ username }: Entry) {
  const user = manifest.users.find((candidate) => candidate.username === username);
  if (!user) throw new Error(`The manifest has no user ${username}.`);
  return user;
}

async function onThisDay(request: APIRequestContext, token: string, { date }: Entry) {
  const day = await get<OnThisDay>(request, token, '/api/v1/flashbacks/on-this-day', {
    date,
  });
  return day.years.flatMap((year) => year.assets);
}

async function hiddenIds(request: APIRequestContext, token: string) {
  const ids: string[] = [];
  let after: string | null = null;
  do {
    const page: HiddenPage = await get(
      request,
      token,
      '/api/v1/assets/hidden',
      after === null ? {} : { after },
    );
    ids.push(...page.items.map((item) => item.asset.id));
    after = page.next;
  } while (after !== null);
  return ids;
}

test.beforeAll(() => {
  manifest = readManifest();
});

test('each user signs in with their password', async ({ request }) => {
  for (const user of manifest.users) {
    const session = await signIn(request, user);
    expect.soft(session.user.id, user.username).toBe(user.id);
  }
});

test('each storage config is still there with its owner and assets', async ({ request }) => {
  const configs = await get<StorageConfig[]>(
    request,
    await adminToken(request),
    '/api/v1/admin/storage-configs',
  );
  for (const { id, ownerId, rootPath } of manifest.storageConfigs) {
    const config = configs.find((candidate) => candidate.id === id);
    expect.soft(config, `storage config ${id}`).toBeDefined();
    if (!config) continue;
    expect.soft(config.ownerId, `storage config ${id}: owner`).toBe(ownerId);
    expect.soft(config.rootPath, `storage config ${id}: root path`).toBe(rootPath);
    expect.soft(config.assetCount, `storage config ${id}: assets`).toBeGreaterThan(0);
  }
});

test('each interaction is still on its asset', async ({ request }) => {
  for (const entry of manifest.interactions) {
    const { accessToken } = await signIn(request, userOf(entry));
    const what = `${entry.username}'s asset ${entry.assetId}`;
    if (entry.liked || entry.starred) {
      const asset = (await onThisDay(request, accessToken, entry)).find(
        (candidate) => candidate.id === entry.assetId,
      );
      expect.soft(asset, `${what} on ${entry.date}`).toBeDefined();
      if (entry.liked) expect.soft(asset?.interaction.liked, `${what}: liked`).toBe(true);
      if (entry.starred) expect.soft(asset?.interaction.starred, `${what}: starred`).toBe(true);
    }
    if (entry.hidden)
      expect
        .soft(await hiddenIds(request, accessToken), `${what}: hidden`)
        .toContain(entry.assetId);
  }
});
