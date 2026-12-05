import type { Client } from 'openapi-fetch';
import type { Received } from './event-stream';
import { answeredUnlessMissing, unlessGone, unlessMissing } from './gone';
import type { components, paths } from './generated/v1';
import type { Authorized, Call } from './session';

type Schemas = components['schemas'];
export type WorkItem = Schemas['WorkItemDto'];
export type WorkItemPage = Schemas['WorkItemPageDto'];
export type WorkKind = Schemas['WorkKind'];
export type WorkItemStatus = Schemas['WorkItemStatus'];
export type QueueableWorkKind = Schemas['QueueableWorkKind'];

export type Following = Received<WorkItem>;

export interface Queued {
  item: WorkItem;
  created: boolean;
}

export interface WorkItems {
  list(after: string | null, signal?: AbortSignal): Promise<WorkItemPage>;
  get(id: string): Promise<WorkItem | null>;
  cancel(id: string): Promise<WorkItem>;
  queue(kind: QueueableWorkKind, storageConfigId: string): Promise<Queued | null>;
  follow(lastEventId: string, signal: AbortSignal, following: Following): Promise<void>;
}

export function createWorkItems(client: Client<paths>, authorized: Authorized): WorkItems {
  return {
    list: (after, signal) =>
      authorized((init) =>
        client.GET('/api/v1/admin/work-items', {
          ...init,
          signal,
          params: { query: { after: after ?? undefined } },
        }),
      ),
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
      const { follow } = await import('./event-stream');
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
