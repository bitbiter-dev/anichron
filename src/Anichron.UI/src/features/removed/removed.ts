import type { ParseKeys } from 'i18next';
import type { ApiClient } from '../../api/client';
import type { RemovedMemory } from '../../api/soft-deleted';
import { loadFailure } from '../../shared/failure';
import { visiting } from '../../shared/library-visit';
import { pagedQuery } from '../../shared/paging';
import { tileOf } from '../../shared/memory-kinds';

export function removedKey() {
  return ['removed'] as const;
}

export function removedQuery(api: ApiClient) {
  return pagedQuery(removedKey(), visiting(api, 'removed', api.softDeleted.page));
}

export function reasonOf({ reason, lastSeenInStorage }: RemovedMemory) {
  return {
    key: `removed.reasons.${reason}`,
    when: {
      key: reason === 'Superseded' ? 'removed.removedAround' : 'removed.lastSeen',
      date: new Date(lastSeenInStorage),
      formatParams: { date: { dateStyle: 'medium' } },
    },
  } as const;
}

export function mediaOf(memory: RemovedMemory) {
  return memory;
}

export function rowOf(memory: RemovedMemory) {
  const { name: kind, live } = tileOf(memory);
  return {
    memory,
    name: memory.path.slice(memory.path.lastIndexOf('/') + 1),
    kind,
    glyph: !memory.proxies.thumbnail && memory.mediaType === 'Video',
    live,
    reason: reasonOf(memory),
  };
}

export type RemovedRow = ReturnType<typeof rowOf>;

export function failureOf(error: Error | null, loaded: boolean): ParseKeys | undefined {
  return loadFailure(loaded ? null : error, 'removed.failed');
}
