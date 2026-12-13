import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import type { ListedMemory, ShowMemories } from './memories';
import type { Authorized } from './session';

export interface HiddenMemory {
  memory: ListedMemory;
  taken: components['schemas']['AssetDateDto'] | null;
  hiddenAt: string;
}

export interface HiddenPage {
  items: HiddenMemory[];
  next: string | null;
  total: number;
}

export interface Hidden {
  page(after: string | null, signal?: AbortSignal): Promise<HiddenPage>;
  setHidden(ids: readonly string[], hidden: boolean): Promise<string[]>;
}

export function createHidden(
  client: Client<paths>,
  authorized: Authorized,
  show: ShowMemories,
): Hidden {
  return {
    async page(after, signal) {
      const page = await authorized((init) =>
        client.GET('/api/v1/assets/hidden', {
          ...init,
          signal,
          params: { query: { after: after ?? undefined } },
        }),
      );
      return show((memoryOf) => ({
        items: page.items.map(({ asset, taken, hiddenAt }) => ({
          memory: memoryOf(asset),
          taken,
          hiddenAt,
        })),
        next: page.next,
        total: page.total,
      }));
    },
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
