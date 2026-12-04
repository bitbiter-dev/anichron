import {
  infiniteQueryOptions,
  queryOptions,
  skipToken,
  type QueryClient,
} from '@tanstack/react-query';
import type { ApiClient } from '../../api/client';
import type { WorkItem, WorkItemPage } from '../../api/work-items';
import { workItemsKey } from './route';

type Live = Readonly<Record<string, WorkItem>>;

export interface Shown {
  id: string;
  showings: number;
}

function listKey() {
  return [...workItemsKey(), 'list'] as const;
}
function liveKey() {
  return [...workItemsKey(), 'live'] as const;
}
function shownKey() {
  return [...workItemsKey(), 'shown'] as const;
}

function instant(text: string) {
  return text.slice(0, -1);
}

function updatedSince(item: WorkItem, other: WorkItem) {
  return instant(item.updatedAt) >= instant(other.updatedAt);
}

function idAfter(item: WorkItem, other: WorkItem) {
  return [item.id, other.id].toSorted()[0] === other.id;
}

function listedBefore(item: WorkItem, other: WorkItem) {
  const [at, otherAt] = [instant(item.requestedAt), instant(other.requestedAt)];
  return at > otherAt || (at === otherAt && idAfter(item, other));
}

export function rowsOf(pages: readonly WorkItemPage[], live: Live, shown?: string) {
  const loaded = pages.flatMap((page) => page.items);
  const tail = pages.at(-1)?.next === null ? undefined : loaded.at(-1);
  const listed = new Set(loaded.map(({ id }) => id));
  const arrived = Object.values(live).filter(
    (item) => !listed.has(item.id) && (!tail || item.id === shown || listedBefore(item, tail)),
  );
  return [
    ...loaded.map((item) => {
      const streamed = live[item.id];
      return streamed && updatedSince(streamed, item) ? streamed : item;
    }),
    ...arrived,
  ].toSorted((item, other) => (listedBefore(item, other) ? -1 : 1));
}

export function merge(queryClient: QueryClient, item: WorkItem) {
  queryClient.setQueryData<Live>(liveKey(), (live = {}) => {
    const shown = live[item.id];
    return !shown || updatedSince(item, shown) ? { ...live, [item.id]: item } : live;
  });
}

export function show(queryClient: QueryClient, id: string) {
  queryClient.setQueryData<Shown | null>(shownKey(), (shown) => ({
    id,
    showings: (shown?.showings ?? 0) + 1,
  }));
}

export function shownQuery() {
  return queryOptions<Shown | null>({
    queryKey: shownKey(),
    queryFn: skipToken,
    initialData: null,
    staleTime: Infinity,
  });
}

export function liveQuery() {
  return queryOptions({
    queryKey: liveKey(),
    queryFn: skipToken,
    initialData: {},
    staleTime: Infinity,
  });
}

export function listQuery(api: ApiClient) {
  return infiniteQueryOptions({
    queryKey: listKey(),
    queryFn: ({ pageParam, signal }) => api.workItems.list(pageParam, signal),
    initialPageParam: null as string | null,
    getNextPageParam: (last: WorkItemPage) => last.next,
    staleTime: Infinity,
  });
}
