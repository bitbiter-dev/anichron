import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import type { RemovedMemory } from '../../api/soft-deleted';
import { usePaging } from '../../shared/use-paging';
import { useSelecting } from '../../shared/use-selecting';
import { failureOf, removedQuery, rowOf } from './removed';
import { useForget } from './use-forget';

function idOf({ id }: RemovedMemory) {
  return id;
}

export function useRemoved() {
  const { api } = useRouter().options.context;
  const { query, items, paging } = usePaging(removedQuery(api), idOf);
  const [opened, setOpened] = useState<number | null>(null);
  const rows = items.map(rowOf);
  const selecting = useSelecting(query, items, idOf, (index) => {
    setOpened(index);
    paging.open(index);
  });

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
    done: selecting.select.cancel,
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
    ...selecting,
    forget,
  };
}

export type RemovedScreen = ReturnType<typeof useRemoved>;
