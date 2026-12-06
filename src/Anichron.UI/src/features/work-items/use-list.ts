import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { WorkItem, WorkItemGroup } from '../../api/work-items';
import { usePaging } from '../../shared/use-paging';
import { countsQuery, listQuery, liveQuery, rowsOf } from './cache';
import type { ShownItem } from './use-shown';
import { failureOf } from './view';

function focus(element: HTMLElement | null) {
  element?.focus();
}

function sizeKey(group: WorkItemGroup) {
  return group === 'Active' ? 'active' : 'finished';
}

export function useList(group: WorkItemGroup, shown: ShownItem | null) {
  const { api } = useRouter().options.context;
  const { query, paging } = usePaging(listQuery(api, group));
  const counts = useQuery(countsQuery(api)).data;
  const items = rowsOf(group, query.data?.pages ?? [], useQuery(liveQuery()).data ?? {}, shown?.id);
  return {
    items,
    size: counts?.[sizeKey(group)] ?? items.length,
    rowOf: (item: WorkItem) => {
      const isShown = item.id === shown?.id;
      return {
        key: shown && isShown ? `${item.id}:${String(shown.press)}` : item.id,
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
