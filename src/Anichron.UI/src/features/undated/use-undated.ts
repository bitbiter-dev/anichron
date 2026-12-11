import { useRouter } from '@tanstack/react-router';
import type { UndatedMemory } from '../../api/undated';
import { useHiddenSeveral } from '../../shared/use-hidden-several';
import { useHideToggle } from '../../shared/use-hide-toggle';
import { usePaging } from '../../shared/use-paging';
import { useSelecting } from '../../shared/use-selecting';
import { failureOf, undatedQuery } from './undated';

function idOf({ memory }: UndatedMemory) {
  return memory.id;
}

export function useUndated() {
  const { api } = useRouter().options.context;
  const { query, items, paging, opened, open, close } = usePaging(undatedQuery(api), idOf);
  const selecting = useSelecting(query, items, idOf, open);
  const toggle = useHideToggle({
    shown: items.length,
    drop: paging.drop,
    restore: paging.restore,
    close,
  });
  const hideSeveral = useHiddenSeveral(
    { hidden: true, done: 'undated.hiddenCount', failed: 'undated.hideFailed' },
    { drop: paging.drop, restore: paging.restore, done: selecting.select.cancel },
  );

  return {
    items,
    loading: query.isPending,
    empty: query.isSuccess && items.length === 0,
    available: items.length > 0,
    failure: failureOf(query.error),
    retry: () => void query.refetch(),
    opened,
    close,
    hide: ({ memory }: UndatedMemory) => {
      toggle(memory.id, true, 'story.hidden');
    },
    hideSelected: () => void hideSeveral(selecting.select.selected),
    move: paging.move,
    attach: paging.attach,
    ...selecting,
  };
}

export type UndatedScreen = ReturnType<typeof useUndated>;
