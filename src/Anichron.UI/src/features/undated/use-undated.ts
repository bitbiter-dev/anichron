import { useRouter } from '@tanstack/react-router';
import type { UndatedMemory } from '../../api/undated';
import { useHiddenSeveral } from '../../shared/use-hidden-several';
import { useHideToggle } from '../../shared/use-hide-toggle';
import { usePagedList } from '../../shared/use-paged-list';
import { failureOf, undatedQuery } from './undated';

function idOf({ memory }: UndatedMemory) {
  return memory.id;
}

export function useUndated() {
  const { api } = useRouter().options.context;
  const list = usePagedList(undatedQuery(api), idOf);
  const { query, items, paging } = list;
  const toggle = useHideToggle({
    shown: items.length,
    drop: paging.drop,
    restore: paging.restore,
    close: list.close,
  });
  const hideSeveral = useHiddenSeveral(
    { hidden: true, done: 'undated.hiddenCount', failed: 'undated.hideFailed' },
    { drop: paging.drop, restore: paging.restore, done: list.select.cancel },
  );

  return {
    ...list,
    available: items.length > 0,
    failure: failureOf(query.error),
    hide: ({ memory }: UndatedMemory) => {
      toggle(memory.id, true, 'story.hidden');
    },
    hideSelected: () => void hideSeveral(list.select.selected),
  };
}

export type UndatedScreen = ReturnType<typeof useUndated>;
