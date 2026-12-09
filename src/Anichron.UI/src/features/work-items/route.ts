export function workItemsKey() {
  return ['work-items'] as const;
}

// Stryker disable next-line BlockStatement
export function workItemsSearch(search: Record<string, unknown>): { item?: string } {
  // Stryker disable next-line ObjectLiteral
  return { item: search.item as string | undefined };
}
