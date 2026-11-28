import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { usePaging } from '../../shared/use-paging';
import { listQuery, liveQuery, rowsOf } from './cache';
import { failureOf } from './view';

export function useList() {
  const { api } = useRouter().options.context;
  const query = useInfiniteQuery(listQuery(api));
  const items = rowsOf(query.data?.pages ?? [], useQuery(liveQuery()).data ?? {});
  usePaging(() => {
    if (query.hasNextPage && !query.isFetchNextPageError)
      void query.fetchNextPage({ cancelRefetch: false });
  }, items.length);
  return {
    items,
    loading: query.isPending,
    empty: query.isSuccess && items.length === 0,
    failure: query.data ? undefined : failureOf(query),
    retry: () => void query.refetch(),
    loadingMore: query.isFetchingNextPage,
    moreFailed: query.isFetchNextPageError && !query.isFetchingNextPage,
    retryMore: () => void query.fetchNextPage(),
  };
}

export type ListScreen = ReturnType<typeof useList>;
