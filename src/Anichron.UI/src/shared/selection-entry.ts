import { defaultParseSearch, type HistoryLocation } from '@tanstack/react-router';

export function selectionSearch(search: Record<string, unknown>): { selecting?: true } {
  return search.selecting === true ? { selecting: true } : {};
}

export function selectingHref(pathname: string) {
  return `${pathname}?selecting=true`;
}

export function selectionEntry({ search, state }: HistoryLocation) {
  return selectionSearch(defaultParseSearch(search)).selecting && state.__TSR_key;
}
