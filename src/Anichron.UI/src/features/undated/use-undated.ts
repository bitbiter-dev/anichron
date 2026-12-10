import { useRouter } from '@tanstack/react-router';
import type { UndatedMemory } from '../../api/undated';
import { useHideToggle } from '../../shared/use-hide-toggle';
import { usePaging } from '../../shared/use-paging';
import { failureOf, undatedQuery } from './undated';

function idOf({ memory }: UndatedMemory) {
  return memory.id;
}

export function useUndated() {
  const { api } = useRouter().options.context;
  const { query, items, paging, opened, open, close } = usePaging(undatedQuery(api), idOf);
  const toggle = useHideToggle({
    shown: items.length,
    drop: paging.drop,
    restore: paging.restore,
    close,
  });

  return {
    items,
    loading: query.isPending,
    empty: query.isSuccess && items.length === 0,
    failure: failureOf(query.error),
    retry: () => void query.refetch(),
    opened,
    open,
    close,
    hide: ({ memory }: UndatedMemory) => {
      toggle(memory.id, true, 'story.hidden');
    },
    move: paging.move,
    attach: paging.attach,
  };
}

export type UndatedScreen = ReturnType<typeof useUndated>;
