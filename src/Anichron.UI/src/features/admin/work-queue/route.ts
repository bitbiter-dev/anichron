import { guidOf } from '../../../shared/search';

export function workItemsKey() {
  return ['work-items'] as const;
}

export function workItemsSearch(search: Record<string, unknown>): { item?: string } {
  return { item: guidOf(search.item) };
}
