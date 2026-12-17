import type { InfiniteData, UseInfiniteQueryResult } from '@tanstack/react-query';
import { type KeyboardEvent, useState } from 'react';
import type { Paged } from './paging';
import type { useSelect } from './use-select';

export interface Counted<Item> extends Paged<Item> {
  total: number;
}

export type CountedQuery<Item, Page extends Counted<Item>> = UseInfiniteQueryResult<
  InfiniteData<Page>
>;

export function shownTotal<Item, Page extends Counted<Item>>(
  query: CountedQuery<Item, Page>,
  shown: number,
) {
  const pages = query.data?.pages ?? [];
  const loaded = pages.reduce((count, page) => count + page.items.length, 0);
  return pages.length > 0 ? (pages.at(-1) as Page).total - (loaded - shown) : 0;
}

export function useSelectAll<Item, Page extends Counted<Item>>(
  query: CountedQuery<Item, Page>,
  select: ReturnType<typeof useSelect>,
  shown: number,
  idOf: (item: Item) => string,
) {
  const [asking, setAsking] = useState(false);
  // Stryker disable next-line ObjectLiteral
  const [asked, setAsked] = useState({ total: 0, remaining: 0 });
  const total = shownTotal(query, shown);

  async function loadAll() {
    let result;
    do result = await query.fetchNextPage({ cancelRefetch: false });
    while (result.hasNextPage && !result.isFetchNextPageError);
    const { pages } = result.data as InfiniteData<Page>;
    select.selectAll(pages.flatMap((page) => page.items.map(idOf)));
  }

  function all() {
    if (!query.hasNextPage) {
      select.selectAll();
      return;
    }
    setAsked({ total, remaining: Math.max(total - shown, 0) });
    setAsking(true);
  }

  const deselects = !query.hasNextPage && select.holdsAll;
  return {
    deselects,
    press: () => {
      if (deselects) select.clear();
      else all();
    },
    key: (event: KeyboardEvent) => {
      if (!select.selecting || event.key !== 'a' || !(event.ctrlKey || event.metaKey)) return;
      event.preventDefault();
      all();
    },
    asking: { isOpen: asking, ...asked },
    cancel: () => {
      setAsking(false);
    },
    confirm: () => {
      setAsking(false);
      void loadAll();
    },
  };
}
