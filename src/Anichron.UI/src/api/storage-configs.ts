import { queryOptions } from '@tanstack/react-query';
import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import { unlessMissing } from './gone';
import { noContent, type Authorized } from './session';

type Schemas = components['schemas'];
export type StorageConfig = Schemas['StorageConfigDto'];
export type NewStorageConfig = Schemas['AddStorageConfigRequest'];

export interface StorageConfigs {
  list(signal?: AbortSignal): Promise<StorageConfig[]>;
  listOf(userId: string, signal?: AbortSignal): Promise<StorageConfig[] | null>;
  add(config: NewStorageConfig): Promise<StorageConfig>;
  disable(id: string): Promise<StorageConfig | null>;
  enable(id: string): Promise<StorageConfig | null>;
  remove(id: string): Promise<true | null>;
}

export function createStorageConfigs(
  client: Client<paths>,
  authorized: Authorized,
): StorageConfigs {
  const path = (id: string) => ({ params: { path: { configId: id } } });
  return {
    list: (signal) =>
      authorized((init) => client.GET('/api/v1/admin/storage-configs', { ...init, signal })),
    listOf: (userId, signal) =>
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
      unlessMissing(authorized, (init) =>
        noContent(
          client.DELETE('/api/v1/admin/storage-configs/{configId}', { ...init, ...path(id) }),
        ),
      ),
  };
}

export function storageConfigsKey() {
  return ['admin', 'storage-configs'] as const;
}

function listKey(userId?: string) {
  return [...storageConfigsKey(), userId ?? 'all'] as const;
}

export function storageConfigsQuery(configs: StorageConfigs) {
  return queryOptions({
    queryKey: listKey(),
    queryFn: ({ signal }) => configs.list(signal),
  });
}

export function ownedConfigsQuery(configs: StorageConfigs, userId: string | undefined) {
  return queryOptions<StorageConfig[] | null>({
    queryKey: listKey(userId),
    queryFn: ({ signal }) =>
      userId === undefined ? configs.list(signal) : configs.listOf(userId, signal),
  });
}
