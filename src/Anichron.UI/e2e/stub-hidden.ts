import type { APIRequestContext, Page } from '@playwright/test';
import type { components } from '../src/api/generated/v1';
import { assetsOfDay, mediaUser, signIn } from './accounts';

type HiddenAssetsPage = components['schemas']['HiddenAssetsPageDto'];

export async function stubHiddenInSeptember(page: Page, request: APIRequestContext) {
  const token = await signIn(request, mediaUser.username, mediaUser.password);
  const items = (await assetsOfDay(request, token)).map((asset) => ({
    asset,
    taken: null,
    hiddenAt: '2025-09-15T09:00:00Z',
  }));
  const hidden: HiddenAssetsPage = { items, next: null, total: items.length };
  await page.route('**/api/v1/assets/hidden*', (route) => route.fulfill({ json: hidden }));
}
