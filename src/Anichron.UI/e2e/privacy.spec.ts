import type {
  APIRequestContext,
  APIResponse,
  PlaywrightWorkerArgs,
  TestInfo,
} from '@playwright/test';
import {
  admin,
  apiContext,
  assetsOfDay,
  bearer,
  createAccount,
  type Credentials,
  mediaDay,
  mediaUser,
  signIn,
  webSignIn,
} from './accounts';
import { expect, test } from './test';

async function webContext(
  { playwright }: Pick<PlaywrightWorkerArgs, 'playwright'>,
  testInfo: TestInfo,
  credentials: Credentials,
) {
  const context = await apiContext({ playwright }, testInfo);
  await webSignIn(context, credentials);
  return context;
}

async function miraProxyAndBurst(request: APIRequestContext) {
  const token = await signIn(request, mediaUser.username, mediaUser.password);
  const assets = await assetsOfDay(request, token);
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
  const miraWeb = await webContext({ playwright }, testInfo, mediaUser);
  const own = await miraWeb.get(mira.proxy);
  expect(own.status()).toBe(200);
  expect(own.headers()['content-type']).toMatch(/^image\//);
  expect((await request.get(members, { headers: bearer(mira.token) })).status()).toBe(200);
  await miraWeb.dispose();

  for (const viewer of [await createAccount(request, { photos: false }), admin]) {
    const web = await webContext({ playwright }, testInfo, viewer);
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
