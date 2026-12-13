import type { Client } from 'openapi-fetch';
import type { paths } from './generated/v1';
import type { ListedMemory, ShowMemories } from './memories';
import type { Authorized } from './session';

export interface UndatedMemory {
  memory: ListedMemory;
  modifiedAt: string;
}

export interface UndatedPage {
  items: UndatedMemory[];
  next: string | null;
  total: number;
}

export interface Undated {
  page(after: string | null, signal?: AbortSignal): Promise<UndatedPage>;
}

export function createUndated(
  client: Client<paths>,
  authorized: Authorized,
  show: ShowMemories,
): Undated {
  return {
    async page(after, signal) {
      const page = await authorized((init) =>
        client.GET('/api/v1/assets/undated', {
          ...init,
          signal,
          params: { query: { after: after ?? undefined } },
        }),
      );
      return show((memoryOf) => ({
        items: page.items.map(({ asset, modifiedAt }) => ({ memory: memoryOf(asset), modifiedAt })),
        next: page.next,
        total: page.total,
      }));
    },
  };
}
