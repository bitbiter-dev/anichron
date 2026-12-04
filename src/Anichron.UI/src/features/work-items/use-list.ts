import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { WorkItem } from '../../api/work-items';
import { usePaging } from '../../shared/use-paging';
import { listQuery, liveQuery, rowsOf, shownQuery } from './cache';
import { failureOf } from './view';

function focus(element: HTMLElement | null) {
  element?.focus();
}

export function useList() {
  const { api } = useRouter().options.context;
  const { query, paging } = usePaging(listQuery(api));
  const shown = useQuery(shownQuery()).data;
  const items = rowsOf(query.data?.pages ?? [], useQuery(liveQuery()).data ?? {}, shown?.id);
  return {
    items,
    rowOf: (item: WorkItem) => {
      const isShown = item.id === shown?.id;
      return {
        key: isShown ? `${item.id}:${String(shown.showings)}` : item.id,
        shown: isShown,
        focus: isShown ? focus : undefined,
      };
    },
    loading: query.isPending,
    empty: query.isSuccess && items.length === 0,
    failure: query.data ? undefined : failureOf(query),
    retry: () => void query.refetch(),
    loadingMore: query.isFetchingNextPage,
    moreFailed: query.isFetchNextPageError && !query.isFetchingNextPage,
    retryMore: () => void query.fetchNextPage(),
    attach: paging.attach,
  };
}

export type ListScreen = ReturnType<typeof useList>;
