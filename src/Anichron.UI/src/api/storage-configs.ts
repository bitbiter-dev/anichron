import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import type { Authorized } from './session';

type Schemas = components['schemas'];
export type StorageConfig = Schemas['ActiveConfigWithOwnerDto'];

export interface StorageConfigs {
  listActive(signal?: AbortSignal): Promise<StorageConfig[]>;
}

export function createStorageConfigs(
  client: Client<paths>,
  authorized: Authorized,
): StorageConfigs {
  return {
    listActive: (signal) =>
      authorized((init) => client.GET('/api/v1/admin/storage-configs', { ...init, signal })),
  };
}
