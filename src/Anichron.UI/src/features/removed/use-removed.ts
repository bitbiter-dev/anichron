import { useRouter } from '@tanstack/react-router';
import { usePagedList } from '../../shared/use-paged-list';
import { failureOf, mediaOf, removedQuery, rowOf } from './removed';
import { useForget } from './use-forget';

export function useRemoved() {
  const { api } = useRouter().options.context;
  const list = usePagedList(removedQuery(api), mediaOf);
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
    forget,
  };
}

export type RemovedScreen = ReturnType<typeof useRemoved>;
