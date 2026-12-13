import { infiniteQueryOptions } from '@tanstack/react-query';
import type { ParseKeys } from 'i18next';
import type { ApiClient } from '../../api/client';
import type { ListedMemory } from '../../api/memories';
import type { UndatedPage } from '../../api/undated';
import { loadFailure } from '../../shared/failure';
import { kindOf, memoryKind } from '../../shared/memory-kinds';

export function undatedKey() {
  return ['undated'] as const;
}

export function undatedQuery(api: ApiClient) {
  return infiniteQueryOptions({
    queryKey: undatedKey(),
    queryFn: ({ pageParam, signal }) => api.undated.page(pageParam, signal),
    initialPageParam: null as string | null,
    getNextPageParam: (last: UndatedPage) => last.next,
    staleTime: Infinity,
  });
}

export function modifiedOf(modifiedAt: string) {
  return {
    modified: new Date(modifiedAt),
    formatParams: { modified: { dateStyle: 'medium' } },
  } as const;
}

export function tileOf(memory: ListedMemory) {
  return {
    name: memoryKind(kindOf(memory)).name(memory),
    live: memory.mediaType === 'LivePhoto',
  };
}

export function failureOf(error: Error | null): ParseKeys | undefined {
  return loadFailure(error, 'undated.failed');
}
