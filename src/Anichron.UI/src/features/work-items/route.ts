import { z } from 'zod/mini';
import { searchOf } from '../../shared/search';

export function workItemsKey() {
  return ['work-items'] as const;
}

export function workItemsSearch(search: Record<string, unknown>) {
  return searchOf(search, 'item', z.optional(z.guid()));
}
