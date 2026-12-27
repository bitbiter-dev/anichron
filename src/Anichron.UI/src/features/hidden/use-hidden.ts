import { useRouter } from '@tanstack/react-router';
import type { HiddenMemory } from '../../api/hidden';
import { burstsKey, daysKey } from '../../shared/memory-queries';
import { useAsked } from '../../shared/use-asked';
import { useSelectableList } from '../../shared/use-selectable-list';
import { hiddenQuery, mediaOf, sectionsOf } from './hidden';
import { useUnhide } from './use-unhide';
import { useUnhideSeveral } from './use-unhide-several';

export function useHidden() {
  const { api, back, queryClient } = useRouter().options.context;
  const list = useSelectableList(hiddenQuery(api), mediaOf, 'hidden.failed', back.to);
  const { items, paging } = list;

  function refresh() {
    void queryClient.invalidateQueries({ queryKey: daysKey() });
    void queryClient.invalidateQueries({ queryKey: burstsKey() });
  }

  const unhideSeveral = useAsked(
    useUnhideSeveral({
      drop: paging.drop,
      restore: paging.restore,
      applied: refresh,
      done: list.select.end,
    }),
    list.select.selecting,
  );

  const unhide = useUnhide({
    shown: items.length,
    drop: paging.drop,
    restore: paging.restore,
    close: list.close,
    saved: refresh,
  });

  return {
    ...list,
    sections: sectionsOf(items, new Date()),
    unhide: ({ memory }: HiddenMemory) => {
      unhide(memory.id);
    },
    unhideSeveral,
  };
}

export type HiddenScreen = ReturnType<typeof useHidden>;
