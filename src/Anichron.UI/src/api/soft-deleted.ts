import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import { type KeysetFetch, keysetPage } from './keyset';
import type { Shown, ShowMemories } from './memories';
import type { Authorized, Session } from './session';

export type RemovedMemory = Shown<components['schemas']['SoftDeletedAssetDto']>;

export interface SoftDeleted {
  page: KeysetFetch<RemovedMemory>;
  purge(ids: readonly string[]): Promise<string[]>;
}

export function createSoftDeleted(
  client: Client<paths>,
  authorized: Authorized,
  show: ShowMemories,
  session: Pick<Session, 'onUserChange'>,
): SoftDeleted {
  const forgotten = new Set<string>();
  session.onUserChange(() => {
    forgotten.clear();
  });
  return {
    page: keysetPage(
      authorized,
      show,
      (init, query) => client.GET('/api/v1/assets/soft-deleted', { ...init, params: { query } }),
      (items, memoryOf) => items.filter(({ id }) => !forgotten.has(id)).map(memoryOf),
    ),
    async purge(ids) {
      const { accepted } = await authorized((init) =>
        client.POST('/api/v1/assets/purges', { ...init, body: { assetIds: [...ids] } }),
      );
      for (const id of accepted) forgotten.add(id);
      return accepted;
    },
  };
}
