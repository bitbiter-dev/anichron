import { useRouter } from '@tanstack/react-router';
import type { HiddenMemory } from '../../api/hidden';
import { burstsKey, daysKey } from '../../shared/memory-queries';
import { useAsked } from '../../shared/use-asked';
import { useHiddenSeveral } from '../../shared/use-hidden-several';
import { useHideToggle } from '../../shared/use-hide-toggle';
import { usePaging } from '../../shared/use-paging';
import { useSelecting } from '../../shared/use-selecting';
import { failureOf, hiddenQuery, sectionsOf } from './hidden';

function idOf({ memory }: HiddenMemory) {
  return memory.id;
}

export function useHidden() {
  const { api, queryClient } = useRouter().options.context;
  const { query, items, paging, opened, open, close } = usePaging(hiddenQuery(api), idOf);
  const selecting = useSelecting(query, items, idOf, open);

  function refresh() {
    void queryClient.invalidateQueries({ queryKey: daysKey() });
    void queryClient.invalidateQueries({ queryKey: burstsKey() });
  }

  const unhideSeveral = useAsked(
    useHiddenSeveral(
      { hidden: false, done: 'hidden.unhiddenCount', failed: 'hidden.unhideFailed' },
      {
        drop: paging.drop,
        restore: paging.restore,
        applied: refresh,
        done: selecting.select.cancel,
      },
    ),
  );

  const toggle = useHideToggle({
    shown: items.length,
    drop: paging.drop,
    restore: paging.restore,
    close,
    saved: refresh,
  });

  return {
    items,
    sections: sectionsOf(items, new Date()),
    loading: query.isPending,
    empty: query.isSuccess && items.length === 0,
    failure: failureOf(query.error),
    retry: () => void query.refetch(),
    loadingMore: query.isFetchingNextPage,
    opened,
    close,
    unhide: ({ memory }: HiddenMemory) => {
      toggle(memory.id, false, 'hidden.unhidden');
    },
    move: paging.move,
    attach: paging.attach,
    ...selecting,
    unhideSeveral,
  };
}

export type HiddenScreen = ReturnType<typeof useHidden>;
