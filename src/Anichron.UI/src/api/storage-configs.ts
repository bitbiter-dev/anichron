import { queryOptions } from '@tanstack/react-query';
import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import { unlessMissing } from './gone';
import type { Authorized, Call } from './session';

type Schemas = components['schemas'];
export type StorageConfig = Schemas['StorageConfigDto'];
export type NewStorageConfig = Schemas['AddStorageConfigRequest'];

export interface StorageConfigs {
  list(userId: string | undefined, signal?: AbortSignal): Promise<StorageConfig[] | null>;
  add(config: NewStorageConfig): Promise<StorageConfig>;
  disable(id: string): Promise<StorageConfig | null>;
  enable(id: string): Promise<StorageConfig | null>;
  remove(id: string): Promise<StorageConfig | true | null>;
}

export function createStorageConfigs(
  client: Client<paths>,
  authorized: Authorized,
): StorageConfigs {
  const path = (id: string) => ({ params: { path: { configId: id } } });
  return {
    list: (userId, signal) =>
      unlessMissing(authorized, (init) =>
        client.GET('/api/v1/admin/storage-configs', {
          ...init,
          signal,
          params: { query: { userId } },
        }),
      ),
    add: (config) =>
      authorized((init) => client.POST('/api/v1/admin/storage-configs', { ...init, body: config })),
    disable: (id) =>
      unlessMissing(authorized, (init) =>
        client.POST('/api/v1/admin/storage-configs/{configId}/disable', { ...init, ...path(id) }),
      ),
    enable: (id) =>
      unlessMissing(authorized, (init) =>
        client.POST('/api/v1/admin/storage-configs/{configId}/enable', { ...init, ...path(id) }),
      ),
    remove: (id) =>
      unlessMissing(authorized, async (init): Promise<Call<StorageConfig | true>> => {
        const answer = await client.DELETE('/api/v1/admin/storage-configs/{configId}', {
          ...init,
          ...path(id),
        });
        return answer.response.status === 204 ? { ...answer, data: true } : answer;
      }),
  };
}

export function storageConfigsKey() {
  return ['admin', 'storage-configs'] as const;
}

export function storageConfigsQuery(configs: StorageConfigs, userId?: string) {
  return queryOptions({
    queryKey: [...storageConfigsKey(), userId ?? 'all'] as const,
    queryFn: ({ signal }) => configs.list(userId, signal),
  });
}
