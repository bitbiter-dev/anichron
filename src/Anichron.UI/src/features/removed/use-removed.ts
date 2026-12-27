import { useRouter } from '@tanstack/react-router';
import { useSelectableList } from '../../shared/use-selectable-list';
import { mediaOf, removedQuery, rowOf } from './removed';
import { useForget } from './use-forget';

export function useRemoved() {
  const { api, back } = useRouter().options.context;
  const list = useSelectableList(removedQuery(api), mediaOf, 'removed.failed', back.to);
  const { query, items, paging } = list;
  const rows = items.map(rowOf);

  const forget = useForget(
    {
      sent: (sent) => {
        if (rows.length === sent.length) list.close();
        paging.drop(sent);
      },
      refused: () => void query.refetch(),
      done: list.select.end,
    },
    list.select.selecting,
  );

  return {
    ...list,
    rows,
    forget,
  };
}

export type RemovedScreen = ReturnType<typeof useRemoved>;
