import type { QueryKey } from '@tanstack/react-query';
import type { ParseKeys } from 'i18next';
import type { MemoryMedia } from '../api/memories';
import { usePagedList } from './use-paged-list';
import type { PagingOptions } from './use-paging';
import type { Counted } from './use-select-all';
import { useSelecting } from './use-selecting';
import type { BackTo } from './use-selection-entry';

export function useSelectableList<Item, Page extends Counted<Item>, Key extends QueryKey>(
  options: PagingOptions<Page, Key>,
  memoryOf: (item: Item) => MemoryMedia,
  failed: ParseKeys,
  backTo: BackTo,
) {
  const list = usePagedList(options, memoryOf, failed);
  return { ...list, ...useSelecting(list.query, list.items, list.idOf, list.open, backTo) };
}
