import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import type { RemovedMemory } from '../../api/soft-deleted';
import { usePaging } from '../../shared/use-paging';
import { failureOf, removedQuery, rowOf } from './removed';
import { useDragSelect } from './use-drag-select';
import { useForget } from './use-forget';
import { useSelect } from './use-select';
import { useSelectAll } from './use-select-all';

export function useRemoved() {
  const { api } = useRouter().options.context;
  const { query, items, paging } = usePaging(removedQuery(api), ({ id }: RemovedMemory) => id);
  const [opened, setOpened] = useState<number | null>(null);
  const rows = items.map(rowOf);
  const select = useSelect(rows.map(({ memory }) => memory.id));
  const drag = useDragSelect(select);
  const selectAll = useSelectAll(query, select, rows.length);

  function close() {
    setOpened(null);
    paging.close();
  }

  const forget = useForget({
    sent: (sent) => {
      if (rows.length === sent.length) close();
      paging.drop(sent);
    },
    refused: () => void query.refetch(),
    done: select.cancel,
  });

  return {
    rows,
    loading: query.isPending,
    empty: query.isSuccess && rows.length === 0,
    failure: failureOf(query.error, query.data !== undefined),
    retry: () => void query.refetch(),
    loadingMore: query.isFetchingNextPage,
    moreFailed: query.isFetchNextPageError && !query.isFetchingNextPage,
    retryMore: () => void query.fetchNextPage(),
    opened,
    close,
    move: paging.move,
    attach: paging.attach,
    select,
    selectAll,
    drag,
    forget,
    press: (index: number, range: boolean) => {
      if (drag.claimed()) return;
      if (select.selecting) select.toggle(index, range);
      else {
        setOpened(index);
        paging.open(index);
      }
    },
  };
}

export type RemovedScreen = ReturnType<typeof useRemoved>;
