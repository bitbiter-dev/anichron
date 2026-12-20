import { expect, test, type APIRequestContext } from '@playwright/test';
import type { components } from '../src/api/generated/v1';
import {
  admin,
  bearer,
  changePassword,
  createUser,
  mediaDay,
  mediaUser,
  signIn,
} from '../e2e/accounts';
import { waitForIngestion } from '../e2e/ingestion';
import { variable, writeManifest, type UpgradeManifest } from './manifest';

type Session = components['schemas']['SessionResponse'];
type OnThisDay = components['schemas']['OnThisDayDto'];
type Interaction = Pick<UpgradeManifest['interactions'][number], 'liked' | 'starred' | 'hidden'>;

async function adminSession(request: APIRequestContext) {
  const temporaryPassword = variable('UPGRADE_ADMIN_PASSWORD');
  const response = await request.post('/api/v1/auth/login/mobile', {
    data: { usernameOrEmail: admin.username, password: temporaryPassword },
  });
  expect(response.status(), await response.text()).toBe(200);
  const { accessToken, user } = (await response.json()) as Session;
  await changePassword(request, accessToken, temporaryPassword, admin.password);
  return user.id;
}

async function assetsOutsideBursts(request: APIRequestContext, token: string) {
  const response = await request.get('/api/v1/flashbacks/on-this-day', {
    headers: bearer(token),
    params: { date: mediaDay },
  });
  expect(response.status(), await response.text()).toBe(200);
  const assets = ((await response.json()) as OnThisDay).years
    .flatMap((year) => year.assets)
    .filter((asset) => asset.burst === null)
    .map((asset) => asset.id)
    .sort();
  const [liked, starred, hidden] = assets;
  if (liked === undefined || starred === undefined || hidden === undefined)
    throw new Error(
      `${mediaUser.username} has fewer than three assets outside a burst on ${mediaDay}.`,
    );
  return { liked, starred, hidden };
}

test('the seed makes what people make', async ({ request }) => {
  const adminId = await adminSession(request);
  const mira = await createUser(request, mediaUser);
  const adminToken = await signIn(request, admin.username, admin.password);
  await waitForIngestion(
    request,
    adminToken,
    [{ name: mediaUser.username, storageConfigId: mira.storageConfigId }],
    { requireBurst: false },
  );

  const token = await signIn(request, mediaUser.username, mediaUser.password);
  const { liked, starred, hidden } = await assetsOutsideBursts(request, token);
  const interactions: [string, Interaction][] = [
    [liked, { liked: true }],
    [starred, { starred: true }],
    [hidden, { hidden: true }],
  ];
  const made: UpgradeManifest['interactions'] = [];
  for (const [assetId, interaction] of interactions) {
    const response = await request.patch(`/api/v1/assets/${assetId}/interaction`, {
      headers: bearer(token),
      data: interaction,
    });
    expect(response.status(), await response.text()).toBe(200);
    made.push({ username: mediaUser.username, assetId, date: mediaDay, ...interaction });
  }

  writeManifest({
    users: [
      { id: adminId, username: admin.username, password: admin.password },
      { id: mira.id, username: mediaUser.username, password: mediaUser.password },
    ],
    storageConfigs: [{ id: mira.storageConfigId, ownerId: mira.id, rootPath: mediaUser.rootPath }],
    interactions: made,
  });
});
