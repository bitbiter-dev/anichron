import { useMemo } from 'react';
import type { MemoryMedia } from '../api/memories';
import { wantedOf } from './browsing';
import { useBrowsing } from './use-browsing';

export interface ListScreen<Item> {
  items: readonly Item[];
  opened: number | null;
  close: () => void;
  move: (index: number) => void;
}

export function useListViewer<Item>(
  screen: ListScreen<Item>,
  start: number,
  memoryOf: (item: Item) => MemoryMedia,
) {
  const { items } = screen;
  const browsing = useBrowsing(
    useMemo(() => items.map(memoryOf), [items, memoryOf]),
    start,
    screen.close,
    { keeps: wantedOf, onMove: screen.move },
  );
  return { browsing, item: items[browsing.index] as Item };
}
