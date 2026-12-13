import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import { type KeysetFetch, keysetPage } from './keyset';
import type { ListedMemory, ShowMemories } from './memories';
import type { Authorized } from './session';

export interface HiddenMemory {
  memory: ListedMemory;
  taken: components['schemas']['AssetDateDto'] | null;
  hiddenAt: string;
}

export interface Hidden {
  page: KeysetFetch<HiddenMemory>;
  setHidden(ids: readonly string[], hidden: boolean): Promise<string[]>;
}

export function createHidden(
  client: Client<paths>,
  authorized: Authorized,
  show: ShowMemories,
): Hidden {
  return {
    page: keysetPage(
      authorized,
      show,
      (init, query) => client.GET('/api/v1/assets/hidden', { ...init, params: { query } }),
      (items, memoryOf) =>
        items.map(({ asset, taken, hiddenAt }) => ({ memory: memoryOf(asset), taken, hiddenAt })),
    ),
    async setHidden(ids, hidden) {
      const { applied } = await authorized((init) =>
        client.PATCH('/api/v1/assets/interactions', {
          ...init,
          body: { assetIds: [...ids], hidden },
        }),
      );
      return applied;
    },
  };
}
