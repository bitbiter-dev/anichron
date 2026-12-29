import { useRouter } from '@tanstack/react-router';
import type { HiddenMemory } from '../../api/hidden';
import { burstsKey, daysKey } from '../../shared/memory-queries';
import { useConfirmation } from '../../shared/use-confirmation';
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

  const unhideSeveral = useUnhideSeveral({
    drop: paging.drop,
    restore: paging.restore,
    applied: refresh,
    done: list.select.end,
  });
  const { ask, confirmation } = useConfirmation(
    (ids: readonly string[]) => ({
      prefix: 'hidden.confirm',
      alert: false,
      values: { count: ids.length },
    }),
    (ids) => void unhideSeveral(ids),
    list.select.selecting,
  );

  const unhide = useUnhide({
    shown: items.length,
    drop: paging.drop,
    restore: paging.restore,
    close: list.close,
    saved: refresh,
  });

  const sections = sectionsOf(items, new Date());

  return {
    ...list,
    sections,
    headed: list.loading || sections.length > 0,
    unhide: ({ memory }: HiddenMemory) => {
      unhide(memory.id);
    },
    askUnhide: (ids: readonly string[]) => () => {
      ask(ids);
    },
    confirmation,
  };
}

export type HiddenScreen = ReturnType<typeof useHidden>;
