import type { ParseKeys } from 'i18next';
import type { ApiClient } from '../../api/client';
import type { UndatedMemory } from '../../api/undated';
import { loadFailure } from '../../shared/failure';
import { pagedQuery } from '../../shared/paging';

export function undatedKey() {
  return ['undated'] as const;
}

export function undatedQuery(api: ApiClient) {
  return pagedQuery(undatedKey(), api.undated.page);
}

export function modifiedOf(modifiedAt: string) {
  return {
    modified: new Date(modifiedAt),
    formatParams: { modified: { dateStyle: 'medium' } },
  } as const;
}

export function memoryOf({ memory }: UndatedMemory) {
  return memory;
}

export function failureOf(error: Error | null): ParseKeys | undefined {
  return loadFailure(error, 'undated.failed');
}
