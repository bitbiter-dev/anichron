import type { Client } from 'openapi-fetch';
import type { Received } from '../event-stream';
import { answeredUnlessMissing, unlessGone, unlessMissing } from '../gone';
import type { components } from '../generated/v1';
import type { Authorized, Call } from '../session';
import type { AdminPaths } from './paths';

type Schemas = components['schemas'];
export type WorkItem = Schemas['WorkItemDto'];
export type WorkItemPage = Schemas['WorkItemPageDto'];
export type WorkItemGroup = Schemas['WorkItemGroup'];
export type WorkItemCounts = Schemas['WorkItemCountsDto'];
export type WorkKind = Schemas['WorkKind'];
export type WorkItemStatus = Schemas['WorkItemStatus'];
export type QueueableWorkKind = Schemas['QueueableWorkKind'];

export type Following = Received<WorkItem>;

export function instant(text: string) {
  return text.slice(0, -1);
}

function idAfter(item: WorkItem, other: WorkItem) {
  return [item.id, other.id].toSorted()[0] === other.id;
}

function activeBefore(item: WorkItem, other: WorkItem) {
  const running = item.status === 'Running';
  if (running !== (other.status === 'Running')) return running;
  const [at, otherAt] = [instant(item.requestedAt), instant(other.requestedAt)];
  return at < otherAt || (at === otherAt && idAfter(other, item));
}

function finishedBefore(item: WorkItem, other: WorkItem) {
  const [at, otherAt] = [instant(item.finishedAt as string), instant(other.finishedAt as string)];
  return at > otherAt || (at === otherAt && idAfter(item, other));
}

interface GroupTraits {
  statuses: readonly WorkItemStatus[];
  count: keyof WorkItemCounts;
  before: (item: WorkItem, other: WorkItem) => boolean;
}

export function workItemGroups(): Readonly<Record<WorkItemGroup, GroupTraits>> {
  return {
    Active: { statuses: ['Queued', 'Running'], count: 'active', before: activeBefore },
    Finished: {
      statuses: ['Succeeded', 'Failed', 'Cancelled'],
      count: 'finished',
      before: finishedBefore,
    },
  };
}

export function groups() {
  return Object.keys(workItemGroups()) as WorkItemGroup[];
}

export function groupOf({ status }: WorkItem): WorkItemGroup {
  return groups().find((group) =>
    workItemGroups()[group].statuses.includes(status),
  ) as WorkItemGroup;
}

export interface Queued {
  item: WorkItem;
  created: boolean;
}

export interface WorkItems {
  list(group: WorkItemGroup, after: string | null, signal?: AbortSignal): Promise<WorkItemPage>;
  counts(signal?: AbortSignal): Promise<WorkItemCounts>;
  get(id: string): Promise<WorkItem | null>;
  cancel(id: string): Promise<WorkItem>;
  queue(kind: QueueableWorkKind, storageConfigId: string): Promise<Queued | null>;
  follow(lastEventId: string, signal: AbortSignal, following: Following): Promise<void>;
}

export function createWorkItems(client: Client<AdminPaths>, authorized: Authorized): WorkItems {
  return {
    list: (group, after, signal) =>
      authorized((init) =>
        client.GET('/api/v1/admin/work-items', {
          ...init,
          signal,
          params: { query: { group, after: after ?? undefined } },
        }),
      ),
    counts: (signal) =>
      authorized((init) => client.GET('/api/v1/admin/work-items/counts', { ...init, signal })),
    get: (id) =>
      unlessMissing(authorized, (init) =>
        client.GET('/api/v1/admin/work-items/{workItemId}', {
          ...init,
          params: { path: { workItemId: id } },
        }),
      ),
    cancel: (id) =>
      authorized(async (init): Promise<Call<WorkItem>> =>
        settled(
          await client.POST('/api/v1/admin/work-items/{workItemId}/cancel', {
            ...init,
            params: { path: { workItemId: id } },
          }),
        ),
      ),
    async queue(kind, storageConfigId) {
      const answered = await answeredUnlessMissing(authorized, (init) =>
        client.POST('/api/v1/admin/work-items', { ...init, body: { kind, storageConfigId } }),
      );
      return answered && { item: answered.value, created: answered.status === 201 };
    },
    async follow(lastEventId, signal, following) {
      const { follow } = await import('../event-stream');
      await follow(
        (id) =>
          unlessGone(authorized, (init) =>
            client.GET('/api/v1/admin/work-items/events', {
              ...init,
              params: { header: { 'Last-Event-ID': id } },
              parseAs: 'stream',
              signal,
            }),
          ),
        lastEventId,
        signal,
        {
          ...following,
          event: (id, data) => {
            following.event(id, JSON.parse(data) as WorkItem);
          },
        },
      );
    },
  };
}

function settled(call: Call<WorkItem>): Call<WorkItem> {
  return call.response.status === 409
    ? { data: call.error as WorkItem, response: call.response }
    : call;
}
