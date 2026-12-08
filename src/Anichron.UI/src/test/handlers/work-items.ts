import { createOpenApiHttp } from 'openapi-msw';
import type { components, paths } from '../../api/generated/v1';
import { groupOf, groups, workItemGroups } from '../../api/work-items';

type Schemas = components['schemas'];
type WorkItem = Schemas['WorkItemDto'];
type StorageConfig = Schemas['ActiveConfigWithOwnerDto'];
type Worker = Schemas['WorkerDto'];
type QueueWorkRequest = Schemas['QueueWorkRequest'];
type WorkSchedule = Schemas['WorkScheduleDto'];
type WorkScheduleLine = Schemas['WorkScheduleLineDto'];

const http = createOpenApiHttp<paths>();

interface Answering<Body, Answer> {
  (status: 200): { json: (body: Body, init: { headers: Record<string, string> }) => Answer };
  untyped: (response: Response) => Answer;
}

function answerOf<Body, Answer>(response: Answering<Body, Answer>, value: Body | Response) {
  return value instanceof Response
    ? response.untyped(value)
    : response(200).json(value, { headers: { Connection: 'close' } });
}

export const itemId = (n: number) => `0199a1b2-c3d4-7e5f-8a9b-${String(n).padStart(12, '0')}`;

export function workItem(n: number, overrides: Partial<WorkItem> = {}): WorkItem {
  const item: WorkItem = {
    id: itemId(n),
    kind: 'Crawl',
    storageConfigId: null,
    requestedBy: null,
    requestedByName: null,
    ownerName: null,
    status: 'Queued',
    attempt: 0,
    stalls: 0,
    claimedBy: null,
    requestedAt: `2026-11-12T12:${String(n).padStart(2, '0')}:00Z`,
    startedAt: null,
    finishedAt: null,
    updatedAt: `2026-11-12T12:${String(n).padStart(2, '0')}:00Z`,
    cancelRequestedAt: null,
    progress: { done: 0, total: null },
    result: null,
    resultIsPartial: false,
    error: null,
    ...overrides,
  };
  return 'finishedAt' in overrides || groupOf(item) === 'Active'
    ? item
    : { ...item, finishedAt: item.updatedAt };
}

type WorkResult = NonNullable<WorkItem['result']>;

export const results = {
  TokenCleanup: { kind: 'TokenCleanup', deleted: 4 },
  WorkItemRetention: {
    kind: 'WorkItemRetention',
    deleted: 12,
    finishedBefore: new Date(2026, 10, 5, 12, 0).toISOString(),
    workersForgotten: 1,
  },
  Crawl: {
    kind: 'Crawl',
    found: 1200,
    processed: 1190,
    failed: 10,
    ingested: 300,
    skippedUnsupported: 2,
    skippedLinks: 1,
    skippedFailing: 3,
    duplicates: { copiesWithin: 5, pairsAcross: 6 },
    reconciliation: { softDeleted: 7, autoRestored: 8, skippedBecause: 'EmptyRoot' },
  },
  BurstDetection: {
    kind: 'BurstDetection',
    checked: 40,
    created: 2,
    merged: 1,
    dissolved: 3,
    matched: 9,
    notMatched: 11,
  },
  CompactPreview: { kind: 'CompactPreview', converted: 9, failed: 1, remaining: 40 },
  ProxySweep: { kind: 'ProxySweep', orphans: 3, bytes: 2048, temporaryFiles: 1, configsGone: 2 },
  ProxyDeletion: {
    kind: 'ProxyDeletion',
    deleted: 5,
    skippedReferenced: 1,
    skippedChanged: 2,
    missing: 3,
    failed: 4,
  },
  AssetPurge: {
    kind: 'AssetPurge',
    purged: 6,
    skippedRestored: 1,
    alreadyGone: 2,
    proxyFilesDeleted: 12,
    proxyFilesKept: 3,
    proxyFilesFailed: 4,
  },
} satisfies { [K in WorkResult['kind']]: Extract<WorkResult, { kind: K }> };

type Group = Schemas['WorkItemGroup'];

export interface Listed {
  group: Group;
  after: string | null;
  bearer: string | null;
}

type Page = Partial<Schemas['WorkItemPageDto']>;

export function workItemPages(
  pages: (after: string | null, group: Group) => Page | Response | Promise<Page | Response>,
  listed: Listed[] = [],
) {
  return http.get('/api/v1/admin/work-items', async ({ request, response }) => {
    const query = new URL(request.url).searchParams;
    const after = query.get('after');
    const group = query.get('group') as Group;
    listed.push({ group, after, bearer: request.headers.get('Authorization') });
    const page = await pages(after, group);
    return answerOf(
      response,
      page instanceof Response
        ? page
        : { items: [], next: null, streamFrom: '2026-11-12T12:00:00Z', ...page },
    );
  });
}

export function inGroups(page: Page) {
  return (_after: string | null, group: Group): Page => ({
    ...page,
    items: page.items?.filter((item) => groupOf(item) === group),
  });
}

export function workItemCounts(
  counts: Schemas['WorkItemCountsDto'] | (() => Schemas['WorkItemCountsDto'] | Response),
  bearers: (string | null)[] = [],
) {
  return http.get('/api/v1/admin/work-items/counts', ({ request, response }) => {
    bearers.push(request.headers.get('Authorization'));
    return answerOf(response, typeof counts === 'function' ? counts() : counts);
  });
}

export function countsOf(items: readonly WorkItem[]) {
  return Object.fromEntries(
    groups().map((group) => [
      workItemGroups()[group].count,
      items.filter((item) => groupOf(item) === group).length,
    ]),
  ) as Schemas['WorkItemCountsDto'];
}

export function cancelAnswers(answer: (id: string) => Response) {
  return http.post('/api/v1/admin/work-items/{workItemId}/cancel', ({ params, response }) =>
    response.untyped(answer(params.workItemId)),
  );
}

export function workItemAnswers(
  answer: (id: string) => WorkItem | Response,
  bearers: (string | null)[] = [],
) {
  return http.get('/api/v1/admin/work-items/{workItemId}', ({ params, request, response }) => {
    if (params.workItemId === 'events' || params.workItemId === 'counts') return undefined;
    bearers.push(request.headers.get('Authorization'));
    const reply = answer(params.workItemId);
    return reply instanceof Response ? response.untyped(reply) : response(200).json(reply);
  });
}

export function storageConfigsAnswers(configs: StorageConfig[]) {
  return http.get('/api/v1/admin/storage-configs', ({ response }) => response(200).json(configs));
}

export function queueWorkAnswers(answer: (body: QueueWorkRequest) => Response) {
  return http.post('/api/v1/admin/work-items', async ({ request, response }) =>
    response.untyped(answer(await request.json())),
  );
}

export function storageConfig(
  id: string,
  ownerName: string,
  rootPath: string,
  served = true,
): StorageConfig {
  return { id, ownerName, rootPath, served };
}

export function worker(name: string, overrides: Partial<Worker> = {}): Worker {
  return {
    name,
    running: true,
    lastSeenAt: '2026-11-12T12:29:55Z',
    servedUser: null,
    current: null,
    ...overrides,
  };
}

export function workersAnswers(
  workers: Worker[] | (() => Worker[] | Response),
  bearers: (string | null)[] = [],
) {
  return http.get('/api/v1/admin/workers', ({ request, response }) => {
    bearers.push(request.headers.get('Authorization'));
    return answerOf(response, typeof workers === 'function' ? workers() : workers);
  });
}

export function scheduleLine(overrides: Partial<WorkScheduleLine> = {}): WorkScheduleLine {
  return {
    ownerName: null,
    storageConfigId: null,
    rootPath: null,
    nextAt: '2026-11-12T16:30:00Z',
    state: 'Upcoming',
    workItemId: null,
    served: null,
    ...overrides,
  };
}

export function ownerLine(
  ownerName: string,
  storageConfigId: string,
  overrides: Partial<WorkScheduleLine> = {},
): WorkScheduleLine {
  return scheduleLine({ ownerName, storageConfigId, served: true, ...overrides });
}

export function schedule(
  kind: WorkSchedule['kind'],
  intervalHours: number,
  lines: WorkScheduleLine[],
): WorkSchedule {
  return { kind, intervalHours, lines };
}

export function workSchedulesAnswers(
  schedules: WorkSchedule[] | (() => WorkSchedule[] | Response),
  bearers: (string | null)[] = [],
) {
  return http.get('/api/v1/admin/work-schedules', ({ request, response }) => {
    bearers.push(request.headers.get('Authorization'));
    return answerOf(response, typeof schedules === 'function' ? schedules() : schedules);
  });
}

export interface ScheduleSave {
  kind: string;
  intervalHours: number;
}

export function workScheduleSaves(
  answer: (save: ScheduleSave) => WorkSchedule | Response,
  saves: ScheduleSave[] = [],
) {
  return http.put('/api/v1/admin/work-schedules/{kind}', async ({ params, request, response }) => {
    const { intervalHours } = await request.json();
    const save = { kind: params.kind, intervalHours };
    saves.push(save);
    const answered = answer(save);
    return answered instanceof Response
      ? response.untyped(answered)
      : response(200).json(answered, { headers: { Connection: 'close' } });
  });
}

export interface Connection {
  lastEventId: string | null;
  bearer: string | null;
  send(id: string, item: WorkItem): void;
  write(text: string): void;
  end(): void;
  drop(): void;
}

const encoder = new TextEncoder();

export function workItemEvents(refusals: ((() => Response) | undefined)[] = []) {
  const connections: Connection[] = [];
  const handler = http.get('/api/v1/admin/work-items/events', ({ request, response }) => {
    const refusal = refusals.shift();
    if (refusal) {
      connections.push({
        ...unopened,
        lastEventId: request.headers.get('Last-Event-ID'),
        bearer: request.headers.get('Authorization'),
      });
      return response.untyped(refusal());
    }
    let controller!: ReadableStreamDefaultController<Uint8Array>;
    let cancelled = false;
    const connection: Connection = {
      lastEventId: request.headers.get('Last-Event-ID'),
      bearer: request.headers.get('Authorization'),
      send(id, item) {
        this.write(`event: work-item\nid: ${id}\ndata: ${JSON.stringify(item)}\n\n`);
      },
      write(text) {
        if (!cancelled) controller.enqueue(encoder.encode(text));
      },
      end() {
        if (!cancelled) controller.close();
      },
      drop() {
        if (!cancelled) controller.error(new TypeError('network error'));
      },
    };
    const body = new ReadableStream<Uint8Array>({
      start(started) {
        controller = started;
      },
      cancel() {
        cancelled = true;
      },
    });
    connections.push(connection);
    return response.untyped(
      new Response(body, { headers: { 'Content-Type': 'text/event-stream' } }),
    );
  });
  return { handler, connections };
}

const unopened: Connection = {
  lastEventId: null,
  bearer: null,
  send: () => undefined,
  write: () => undefined,
  end: () => undefined,
  drop: () => undefined,
};
