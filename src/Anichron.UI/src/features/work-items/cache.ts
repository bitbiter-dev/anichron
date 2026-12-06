import {
  infiniteQueryOptions,
  queryOptions,
  skipToken,
  type QueryClient,
} from '@tanstack/react-query';
import type { ApiClient } from '../../api/client';
import type { WorkItem, WorkItemGroup, WorkItemPage } from '../../api/work-items';
import { workItemsKey } from './route';

type Live = Readonly<Record<string, WorkItem>>;

function listKey(group: WorkItemGroup) {
  return [...workItemsKey(), 'list', group] as const;
}
function countsKey() {
  return [...workItemsKey(), 'counts'] as const;
}
function liveKey() {
  return [...workItemsKey(), 'live'] as const;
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

export function groupOf({ status }: WorkItem): WorkItemGroup {
  return status === 'Queued' || status === 'Running' ? 'Active' : 'Finished';
}

function tierOf({ status }: WorkItem) {
  return status === 'Running' ? 0 : 1;
}

function activeBefore(item: WorkItem, other: WorkItem) {
  if (tierOf(item) !== tierOf(other)) return tierOf(item) < tierOf(other);
  const [at, otherAt] = [instant(item.requestedAt), instant(other.requestedAt)];
  return at < otherAt || (at === otherAt && idAfter(other, item));
}

function finishedBefore(item: WorkItem, other: WorkItem) {
  const [at, otherAt] = [instant(item.finishedAt as string), instant(other.finishedAt as string)];
  return at > otherAt || (at === otherAt && idAfter(item, other));
}

function orderOf(group: WorkItemGroup) {
  return group === 'Active' ? activeBefore : finishedBefore;
}

export function rowsOf(
  group: WorkItemGroup,
  pages: readonly WorkItemPage[],
  live: Live,
  shown: string | undefined,
) {
  const before = orderOf(group);
  const loaded = pages.flatMap((page) => page.items);
  const tail = pages.at(-1)?.next === null ? undefined : loaded.at(-1);
  const listed = new Set(loaded.map(({ id }) => id));
  const arrived = Object.values(live).filter(
    (item) => !listed.has(item.id) && (!tail || item.id === shown || before(item, tail)),
  );
  return [
    ...loaded.map((item) => {
      const streamed = live[item.id];
      return streamed && updatedSince(streamed, item) ? streamed : item;
    }),
    ...arrived,
  ]
    .filter((item) => groupOf(item) === group)
    .toSorted((item, other) => (before(item, other) ? -1 : 1));
}

export function earliest(first: string | undefined, second: string | undefined) {
  if (first === undefined || second === undefined) return undefined;
  return instant(first) <= instant(second) ? first : second;
}

export function merge(queryClient: QueryClient, item: WorkItem) {
  queryClient.setQueryData<Live>(liveKey(), (live = {}) => {
    const shown = live[item.id];
    return !shown || updatedSince(item, shown) ? { ...live, [item.id]: item } : live;
  });
  if (item.status !== 'Running') void queryClient.invalidateQueries({ queryKey: countsKey() });
}

export function liveGroupOf(queryClient: QueryClient, id: string) {
  const item = queryClient.getQueryData<Live>(liveKey())?.[id];
  return item && groupOf(item);
}

export function liveQuery() {
  return queryOptions({
    queryKey: liveKey(),
    queryFn: skipToken,
    initialData: {},
    staleTime: Infinity,
  });
}

export function listQuery(api: ApiClient, group: WorkItemGroup) {
  return infiniteQueryOptions({
    queryKey: listKey(group),
    queryFn: ({ pageParam, signal }) => api.workItems.list(group, pageParam, signal),
    initialPageParam: null as string | null,
    getNextPageParam: (last: WorkItemPage) => last.next,
    staleTime: Infinity,
  });
}

export function countsQuery(api: ApiClient) {
  return queryOptions({
    queryKey: countsKey(),
    queryFn: ({ signal }) => api.workItems.counts(signal),
    staleTime: Infinity,
  });
}

export function groups(): readonly WorkItemGroup[] {
  return ['Active', 'Finished'];
}
