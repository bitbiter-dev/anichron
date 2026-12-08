export function workItemsKey() {
  return ['work-items'] as const;
}

export function workItemsSearch(search: Record<string, unknown>): { item?: string } {
  return { item: typeof search.item === 'string' ? search.item : undefined };
}
