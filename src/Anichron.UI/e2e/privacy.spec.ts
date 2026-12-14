import type {
  APIRequestContext,
  APIResponse,
  PlaywrightWorkerArgs,
  TestInfo,
} from '@playwright/test';
import type { components } from '../src/api/generated/v1';
import {
  admin,
  apiContext,
  bearer,
  createAccount,
  type Credentials,
  mediaDay,
  mediaUser,
  signIn,
} from './accounts';
import { expect, test } from './test';

type OnThisDay = components['schemas']['OnThisDayDto'];

async function webSignIn(
  { playwright }: Pick<PlaywrightWorkerArgs, 'playwright'>,
  testInfo: TestInfo,
  { username, password }: Credentials,
) {
  const context = await apiContext({ playwright }, testInfo);
  const response = await context.post('/api/v1/auth/login', {
    data: { usernameOrEmail: username, password },
  });
  expect(response.status(), await response.text()).toBe(200);
  return context;
}

async function miraProxyAndBurst(request: APIRequestContext) {
  const token = await signIn(request, mediaUser.username, mediaUser.password);
  const response = await request.get('/api/v1/flashbacks/on-this-day', {
    headers: bearer(token),
    params: { date: mediaDay },
  });
  expect(response.status(), await response.text()).toBe(200);
  const assets = ((await response.json()) as OnThisDay).years.flatMap((year) => year.assets);
  const proxied = assets.find((asset) => asset.proxies.preview !== null);
  const burstId = assets.find((asset) => asset.burst !== null)?.burst?.burstId;
  if (proxied?.proxies.preview == null || burstId === undefined)
    throw new Error(`Mira has no proxied asset or burst on ${mediaDay}.`);
  return { token, assetId: proxied.id, proxy: `/api/v1/${proxied.proxies.preview}`, burstId };
}

function expectNotFound(response: APIResponse, what: string) {
  expect(response.status(), what).toBe(404);
  expect(response.headers()['content-type'], what).toContain('application/problem+json');
}

test("mira's proxy, interaction and burst are not found for another user or the admin", async ({
  playwright,
  request,
}, testInfo) => {
  const mira = await miraProxyAndBurst(request);
  const members = `/api/v1/bursts/${mira.burstId}/assets`;
  const miraWeb = await webSignIn({ playwright }, testInfo, mediaUser);
  const own = await miraWeb.get(mira.proxy);
  expect(own.status()).toBe(200);
  expect(own.headers()['content-type']).toMatch(/^image\//);
  expect((await request.get(members, { headers: bearer(mira.token) })).status()).toBe(200);
  await miraWeb.dispose();

  for (const viewer of [await createAccount(request, { photos: false }), admin]) {
    const web = await webSignIn({ playwright }, testInfo, viewer);
    const token = await signIn(request, viewer.username, viewer.password);

    expectNotFound(await web.get(mira.proxy), `${viewer.username}: proxy`);
    expectNotFound(
      await request.patch(`/api/v1/assets/${mira.assetId}/interaction`, {
        headers: bearer(token),
        data: { starred: true },
      }),
      `${viewer.username}: interaction`,
    );
    expectNotFound(
      await request.get(members, { headers: bearer(token) }),
      `${viewer.username}: burst members`,
    );
    await web.dispose();
  }
});
