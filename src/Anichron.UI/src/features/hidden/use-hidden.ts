import { useRouter } from '@tanstack/react-router';
import type { HiddenMemory } from '../../api/hidden';
import { burstsKey, daysKey } from '../../shared/memory-queries';
import { useAsked } from '../../shared/use-asked';
import { useHiddenSeveral } from '../../shared/use-hidden-several';
import { useHideToggle } from '../../shared/use-hide-toggle';
import { usePagedList } from '../../shared/use-paged-list';
import { failureOf, hiddenQuery, sectionsOf } from './hidden';

function idOf({ memory }: HiddenMemory) {
  return memory.id;
}

export function useHidden() {
  const { api, queryClient } = useRouter().options.context;
  const list = usePagedList(hiddenQuery(api), idOf);
  const { query, items, paging } = list;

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
        done: list.select.cancel,
      },
    ),
  );

  const toggle = useHideToggle({
    shown: items.length,
    drop: paging.drop,
    restore: paging.restore,
    close: list.close,
    saved: refresh,
  });

  return {
    ...list,
    sections: sectionsOf(items, new Date()),
    failure: failureOf(query.error),
    unhide: ({ memory }: HiddenMemory) => {
      toggle(memory.id, false, 'hidden.unhidden');
    },
    unhideSeveral,
  };
}

export type HiddenScreen = ReturnType<typeof useHidden>;
