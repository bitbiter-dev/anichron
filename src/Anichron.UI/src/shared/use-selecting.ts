import type { Counted, CountedQuery } from './use-select-all';
import { useDragSelect } from './use-drag-select';
import { useSelect } from './use-select';
import { useSelectAll } from './use-select-all';
import type { BackTo } from './use-selection-entry';

export function useSelecting<Item, Page extends Counted<Item>>(
  query: CountedQuery<Item, Page>,
  items: readonly Item[],
  idOf: (item: Item) => string,
  open: (index: number) => void,
  backTo: BackTo,
) {
  const select = useSelect(items.map(idOf), backTo);
  const drag = useDragSelect(select);
  const selectAll = useSelectAll(query, select, items.length, idOf);
  return {
    select,
    drag,
    selectAll,
    press: (index: number, range: boolean) => {
      if (drag.claimed()) return;
      if (select.selecting) select.toggle(index, range);
      else open(index);
    },
  };
}

export type Selecting = ReturnType<typeof useSelecting>;
