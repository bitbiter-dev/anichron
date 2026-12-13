import type { Client } from 'openapi-fetch';
import type { paths } from './generated/v1';
import { type KeysetFetch, keysetPage } from './keyset';
import type { ListedMemory, ShowMemories } from './memories';
import type { Authorized } from './session';

export interface UndatedMemory {
  memory: ListedMemory;
  modifiedAt: string;
}

export interface Undated {
  page: KeysetFetch<UndatedMemory>;
}

export function createUndated(
  client: Client<paths>,
  authorized: Authorized,
  show: ShowMemories,
): Undated {
  return {
    page: keysetPage(
      authorized,
      show,
      (init, query) => client.GET('/api/v1/assets/undated', { ...init, params: { query } }),
      (items, memoryOf) =>
        items.map(({ asset, modifiedAt }) => ({ memory: memoryOf(asset), modifiedAt })),
    ),
  };
}
