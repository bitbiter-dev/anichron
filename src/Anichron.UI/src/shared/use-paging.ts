import {
  type InfiniteData,
  InfiniteQueryObserver,
  type InfiniteQueryObserverOptions,
  type QueryKey,
  useInfiniteQuery,
} from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useState, useSyncExternalStore } from 'react';
import { createPaging, type Paged, shownOf } from './paging';

type PagingOptions<Page, Key extends QueryKey> = InfiniteQueryObserverOptions<
  Page,
  Error,
  InfiniteData<Page>,
  Key,
  string | null
>;

export function usePaging<Item, Page extends Paged<Item>, Key extends QueryKey>(
  options: PagingOptions<Page, Key>,
  idOf: (item: Item) => string,
) {
  const { queryClient } = useRouter().options.context;
  const query = useInfiniteQuery(options);
  const [paging] = useState(() =>
    createPaging<Item, Page, Key>(new InfiniteQueryObserver(queryClient, options), idOf),
  );
  const dropped = useSyncExternalStore(paging.subscribe, paging.dropped);
  return { query, items: shownOf(query.data?.pages ?? [], dropped, idOf), paging };
}
