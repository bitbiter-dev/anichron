import { createOpenApiHttp } from 'openapi-msw';
import { mostInteractedAssets } from '../../api/generated/limits';
import type { components, paths } from '../../api/generated/v1';
import { problemResponse } from './auth';
import { memory } from './flashbacks';
import { answerOf, shaped } from './answer';

type Schemas = components['schemas'];

const http = createOpenApiHttp<paths>();

type Page = Omit<Schemas['HiddenAssetsPageDto'], 'total'> & { total?: number };
type Answer = Page | Response | Promise<Page | Response>;

export function hiddenMemory(
  id: string,
  hiddenAt: Date,
  overrides: Partial<Schemas['AssetDto']> = {},
): Schemas['HiddenAssetDto'] {
  return {
    asset: memory(id, 2019, {
      month: 11,
      day: 12,
      interaction: { starred: false, liked: false, hidden: true, displayWeight: 1 },
      ...overrides,
    }),
    hiddenAt: hiddenAt.toISOString(),
  };
}

export function hiddenAnswers(answer: (after: string | null) => Answer) {
  return http.get('/api/v1/assets/hidden', async ({ request, response }) => {
    const page = await answer(new URL(request.url).searchParams.get('after'));
    return answerOf(
      response,
      shaped(page, (shown) => ({ total: shown.items.length, ...shown })),
    );
  });
}

export interface HiddenSet {
  ids: string[];
  hidden: boolean;
}

export function setHiddenAnswers(
  sent: HiddenSet[],
  answer: (set: HiddenSet) => string[] | Response | Promise<string[] | Response> = ({ ids }) => ids,
) {
  return http.patch('/api/v1/assets/interactions', async ({ request, response }) => {
    const { assetIds, hidden } = await request.json();
    if (assetIds.length > mostInteractedAssets)
      return response.untyped(problemResponse(400, 'invalid_asset_count'));
    const set = { ids: assetIds, hidden };
    sent.push(set);
    const applied = await answer(set);
    return answerOf(
      response,
      shaped(applied, (ids) => ({ applied: ids })),
    );
  });
}
