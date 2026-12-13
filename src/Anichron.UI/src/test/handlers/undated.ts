import { createOpenApiHttp } from 'openapi-msw';
import type { components, paths } from '../../api/generated/v1';
import { listedMemory } from './flashbacks';
import { answerOf, shaped } from './answer';

type Schemas = components['schemas'];

const http = createOpenApiHttp<paths>();

type Page = Omit<Schemas['UndatedAssetsPageDto'], 'total'> & { total?: number };
type Answer = Page | Response | Promise<Page | Response>;

export function undatedMemory(
  id: string,
  modifiedAt: Date,
  overrides: Partial<Schemas['ListedAssetDto']> = {},
): Schemas['UndatedAssetDto'] {
  return {
    asset: listedMemory(id, overrides),
    modifiedAt: modifiedAt.toISOString(),
  };
}

export function undatedAnswers(answer: (after: string | null, bearer: string | null) => Answer) {
  return http.get('/api/v1/assets/undated', async ({ request, response }) => {
    const page = await answer(
      new URL(request.url).searchParams.get('after'),
      request.headers.get('Authorization'),
    );
    return answerOf(
      response,
      shaped(page, (shown) => ({ total: shown.items.length, ...shown })),
    );
  });
}
