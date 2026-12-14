import type { QueryKey } from '@tanstack/react-query';
import type { MemoryMedia } from '../api/memories';
import { type Counted, shownTotal } from './use-select-all';
import { pageStateOf, type PagingOptions, usePaging } from './use-paging';
import { useSelecting } from './use-selecting';

export function usePagedList<Item, Page extends Counted<Item>, Key extends QueryKey>(
  options: PagingOptions<Page, Key>,
  memoryOf: (item: Item) => MemoryMedia,
) {
  function idOf(item: Item) {
    return memoryOf(item).id;
  }
  const { query, items, paging, opened, open, close } = usePaging(options, idOf);
  const selecting = useSelecting(query, items, idOf, open);
  return {
    query,
    items,
    paging,
    opened,
    open,
    close,
    memoryOf,
    ...pageStateOf(query, items.length),
    total: items.length > 0 ? shownTotal(query.data?.pages ?? [], items.length) : undefined,
    move: paging.move,
    attach: paging.attach,
    ...selecting,
  };
}
