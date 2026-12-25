import { createOpenApiHttp } from 'openapi-msw';
import type { paths } from '../../api/generated/v1';
import type { NewStorageConfig, StorageConfig } from '../../api/admin/storage-configs';
import { answerOf } from './answer';

const http = createOpenApiHttp<paths>();

type Answer = StorageConfig | Response;

export function storageConfig(
  id: string,
  ownerName: string,
  rootPath: string,
  overrides: Partial<StorageConfig> = {},
): StorageConfig {
  return {
    id,
    rootPath,
    ownerId: `owner-${ownerName}`,
    ownerName,
    served: true,
    isDisabled: false,
    isStopping: false,
    assetCount: 0,
    stoppingItemId: null,
    ...overrides,
  };
}

type ListAnswer = StorageConfig[] | Response;

export function storageConfigsAnswers(
  configs: ListAnswer | ((userId: string | null) => ListAnswer | Promise<ListAnswer>),
) {
  return http.get('/api/v1/admin/storage-configs', async ({ request, response }) => {
    const userId = new URL(request.url).searchParams.get('userId');
    const answer = typeof configs === 'function' ? await configs(userId) : configs;
    return answerOf(response, answer);
  });
}

export function addStorageConfigAnswers(answer: (body: NewStorageConfig) => Answer) {
  return http.post('/api/v1/admin/storage-configs', async ({ request, response }) => {
    return answerOf(response, answer(await request.json()), { status: 201 });
  });
}

export function disableStorageConfigAnswers(answer: (id: string) => Answer) {
  return http.post('/api/v1/admin/storage-configs/{configId}/disable', ({ params, response }) => {
    return answerOf(response, answer(params.configId));
  });
}

export function enableStorageConfigAnswers(answer: (id: string) => Answer) {
  return http.post('/api/v1/admin/storage-configs/{configId}/enable', ({ params, response }) => {
    return answerOf(response, answer(params.configId));
  });
}

export function removeStorageConfigAnswers(answer: (id: string) => Answer | null) {
  return http.delete('/api/v1/admin/storage-configs/{configId}', ({ params, response }) => {
    const row = answer(params.configId);
    if (row === null) return response(204).empty();
    return answerOf(response, row, { status: 202 });
  });
}
