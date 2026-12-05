import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import type { HiddenMemory } from '../../api/hidden';
import { burstsKey, daysKey } from '../../shared/memory-queries';
import { usePaging } from '../../shared/use-paging';
import { useSelecting } from '../../shared/use-selecting';
import { failureOf, hiddenQuery, sectionsOf } from './hidden';
import { useUnhideSeveral } from './use-unhide-several';

function idOf({ memory }: HiddenMemory) {
  return memory.id;
}

export function useHidden() {
  const { api, queryClient, toasts } = useRouter().options.context;
  const { query, items, paging } = usePaging(hiddenQuery(api), idOf);
  const [opened, setOpened] = useState<number | null>(null);
  const selecting = useSelecting(query, items, idOf, (index) => {
    setOpened(index);
    paging.open(index);
  });

  function close() {
    setOpened(null);
    paging.close();
  }

  function refresh() {
    void queryClient.invalidateQueries({ queryKey: daysKey() });
    void queryClient.invalidateQueries({ queryKey: burstsKey() });
  }

  const unhideSeveral = useUnhideSeveral({
    drop: paging.drop,
    restore: paging.restore,
    applied: refresh,
    done: selecting.select.cancel,
  });

  function send(id: string, hidden: boolean, rollBack: () => void) {
    api.assets.interact(id, { hidden }).then(refresh, () => {
      rollBack();
      toasts.show({ message: 'story.notSaved' });
    });
  }

  function hideAgain({ memory }: HiddenMemory) {
    paging.restore([memory.id]);
    send(memory.id, true, () => {
      paging.drop([memory.id]);
    });
  }

  function unhide(item: HiddenMemory) {
    const { id } = item.memory;
    if (items.length === 1) close();
    paging.drop([id]);
    const key = toasts.show({
      message: 'hidden.unhidden',
      action: {
        label: 'story.undo',
        onAction: () => {
          hideAgain(item);
        },
      },
    });
    send(id, false, () => {
      toasts.close(key);
      paging.restore([id]);
    });
  }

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
    unhide,
    move: paging.move,
    attach: paging.attach,
    ...selecting,
    unhideSeveral,
  };
}

export type HiddenScreen = ReturnType<typeof useHidden>;
