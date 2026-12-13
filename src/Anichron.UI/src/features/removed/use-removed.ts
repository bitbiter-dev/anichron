import { useRouter } from '@tanstack/react-router';
import type { RemovedMemory } from '../../api/soft-deleted';
import { usePagedList } from '../../shared/use-paged-list';
import { failureOf, removedQuery, rowOf } from './removed';
import { useForget } from './use-forget';

function idOf({ id }: RemovedMemory) {
  return id;
}

export function useRemoved() {
  const { api } = useRouter().options.context;
  const list = usePagedList(removedQuery(api), idOf);
  const { query, items, paging } = list;
  const rows = items.map(rowOf);

  const forget = useForget({
    sent: (sent) => {
      if (rows.length === sent.length) list.close();
      paging.drop(sent);
    },
    refused: () => void query.refetch(),
    done: list.select.cancel,
  });

  return {
    ...list,
    rows,
    failure: failureOf(query.error, query.data !== undefined),
    moreFailed: query.isFetchNextPageError && !query.isFetchingNextPage,
    retryMore: () => void query.fetchNextPage(),
    forget,
  };
}

export type RemovedScreen = ReturnType<typeof useRemoved>;
