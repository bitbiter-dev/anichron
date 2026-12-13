import type { QueryKey } from '@tanstack/react-query';
import type { Counted } from './use-select-all';
import { type PagingOptions, usePaging } from './use-paging';
import { useSelecting } from './use-selecting';

export function usePagedList<Item, Page extends Counted<Item>, Key extends QueryKey>(
  options: PagingOptions<Page, Key>,
  idOf: (item: Item) => string,
) {
  const { query, items, paging, opened, open, close } = usePaging(options, idOf);
  const selecting = useSelecting(query, items, idOf, open);
  return {
    query,
    items,
    paging,
    opened,
    open,
    close,
    loading: query.isPending,
    empty: query.isSuccess && items.length === 0,
    loadingMore: query.isFetchingNextPage,
    retry: () => void query.refetch(),
    move: paging.move,
    attach: paging.attach,
    ...selecting,
  };
}
