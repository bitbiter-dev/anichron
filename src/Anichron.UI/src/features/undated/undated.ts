import type { ApiClient } from '../../api/client';
import type { UndatedMemory } from '../../api/undated';
import { visiting } from '../../shared/library-visit';
import { pagedQuery } from '../../shared/paging';

export function undatedKey() {
  return ['undated'] as const;
}

export function undatedQuery(api: ApiClient) {
  return pagedQuery(undatedKey(), visiting(api, 'undated', api.undated.page));
}

export function modifiedOf(modifiedAt: string) {
  return {
    modified: new Date(modifiedAt),
    formatParams: { modified: { dateStyle: 'medium' } },
  } as const;
}

export function mediaOf({ memory }: UndatedMemory) {
  return memory;
}
