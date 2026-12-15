import type { QueryKey } from '@tanstack/react-query';
import type { ParseKeys } from 'i18next';
import { useState } from 'react';
import type { MemoryMedia } from '../api/memories';
import { type Counted, shownTotal } from './use-select-all';
import { pageStateOf, type PagingOptions, usePaging } from './use-paging';
import { useSelecting } from './use-selecting';

export function usePagedList<Item, Page extends Counted<Item>, Key extends QueryKey>(
  options: PagingOptions<Page, Key>,
  memoryOf: (item: Item) => MemoryMedia,
  failed: ParseKeys,
) {
  function idOf(item: Item) {
    return memoryOf(item).id;
  }
  const { query, items, paging } = usePaging(options, idOf);
  const [opened, setOpened] = useState<number | null>(null);
  function open(index: number) {
    setOpened(index);
    paging.open(index);
  }
  function close() {
    setOpened(null);
    paging.close();
  }
  const selecting = useSelecting(query, items, idOf, open);
  return {
    query,
    items,
    paging,
    opened,
    open,
    close,
    memoryOf,
    ...pageStateOf(query, items.length, failed),
    total: items.length > 0 ? shownTotal(query, items.length) : undefined,
    move: paging.move,
    attach: paging.attach,
    ...selecting,
  };
}
