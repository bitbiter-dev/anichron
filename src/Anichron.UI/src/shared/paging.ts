import {
  type InfiniteData,
  type InfiniteQueryObserver,
  infiniteQueryOptions,
  type QueryKey,
} from '@tanstack/react-query';
import { createChanges } from './listen';

const loadAheadMemories = 3;

export interface Paged<Item> {
  items: readonly Item[];
}

export type PagingObserver<Page, Key extends QueryKey> = InfiniteQueryObserver<
  Page,
  Error,
  InfiniteData<Page>,
  Key,
  string | null
>;

export function pagedQuery<Page extends { next: string | null }, Key extends QueryKey>(
  key: Key,
  page: (after: string | null, signal: AbortSignal) => Promise<Page>,
) {
  return infiniteQueryOptions({
    queryKey: key,
    queryFn: ({ pageParam, signal }) => page(pageParam, signal),
    initialPageParam: null as string | null,
    getNextPageParam: (last: Page) => last.next,
    staleTime: Infinity,
  });
}

export function shownOf<Item>(
  data: { pages: readonly Paged<Item>[] } | undefined,
  dropped: ReadonlySet<string>,
  idOf?: (item: Item) => string,
) {
  const items = (data?.pages ?? []).flatMap((page) => page.items);
  return idOf ? items.filter((item) => !dropped.has(idOf(item))) : items;
}

export function createPaging<Item, Page extends Paged<Item>, Key extends QueryKey>(
  observer: PagingObserver<Page, Key>,
  idOf?: (item: Item) => string,
) {
  const changes = createChanges();
  let dropped: ReadonlySet<string> = new Set();
  let at: number | null = null;
  let seen = false;

  function check(sentinel: boolean) {
    const { data, hasNextPage, isFetchNextPageError } = observer.getCurrentResult();
    if (!hasNextPage || isFetchNextPageError) return;
    const count = shownOf(data, dropped, idOf).length;
    const near = at !== null && at >= count - loadAheadMemories;
    if (near || (sentinel && seen)) void observer.fetchNextPage({ cancelRefetch: false });
  }

  function input(change: () => void) {
    change();
    check(true);
  }

  function edit(change: (ids: Set<string>) => void) {
    input(() => {
      const ids = new Set(dropped);
      change(ids);
      dropped = ids;
      changes.notify();
    });
  }

  const show = (index: number) => {
    input(() => {
      at = index;
    });
  };

  return {
    dropped: () => dropped,
    subscribe: (listener: () => void) => {
      const stops = [
        changes.subscribe(listener),
        observer.subscribe(({ isFetching }) => {
          if (!isFetching) check(false);
        }),
      ];
      return () => {
        for (const stop of stops) stop();
      };
    },
    drop: (ids: readonly string[]) => {
      edit((left) => {
        for (const id of ids) left.add(id);
      });
    },
    restore: (ids: readonly string[]) => {
      edit((left) => {
        for (const id of ids) left.delete(id);
      });
    },
    open: show,
    move: show,
    close: () => {
      input(() => {
        at = null;
      });
    },
    attach: (sentinel: Element | null) => {
      const watch = new IntersectionObserver(
        (entries) => {
          input(() => {
            for (const { isIntersecting } of entries) seen = isIntersecting;
          });
        },
        { rootMargin: '0px 0px 800px 0px' },
      );
      watch.observe(sentinel as Element);
      return () => {
        watch.disconnect();
      };
    },
  };
}
