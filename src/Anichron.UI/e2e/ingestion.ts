import { expect, type APIRequestContext } from '@playwright/test';
import type { components } from '../src/api/generated/v1';
import { bearer, pause } from './accounts';

type Schemas = components['schemas'];
type WorkItem = Schemas['WorkItemDto'];
type WorkItemPage = Schemas['WorkItemPageDto'];

const waitSeconds = 300;
const crawlMilliseconds = 60_000;
const logs = "the stack's logs";

export async function listFinishedWorkItems(request: APIRequestContext, token: string) {
  const response = await request.get('/api/v1/admin/work-items', {
    headers: bearer(token),
    params: { group: 'Finished', pageSize: 200 },
  });
  if (response.status() !== 200) throw new Error(await response.text());
  return ((await response.json()) as WorkItemPage).items;
}

async function itemsOf(
  request: APIRequestContext,
  token: string,
  kind: Schemas['WorkKind'],
  { name, storageConfigId }: Library,
) {
  const ours = (await listFinishedWorkItems(request, token)).filter(
    (item) => item.kind === kind && item.storageConfigId === storageConfigId,
  );
  const failed = ours.find((item) => item.status === 'Failed' || item.status === 'Cancelled');
  if (failed)
    throw new Error(`${name}: ${kind} ${failed.status}: ${failed.error ?? ''}. See ${logs}.`);
  return ours.filter((item) => item.status === 'Succeeded');
}

async function ingested(
  request: APIRequestContext,
  token: string,
  library: Library,
  { requireBurst }: Expectations,
) {
  const [crawl] = await itemsOf(request, token, 'Crawl', library);
  if (!crawl) return false;
  if (crawl.result?.kind !== 'Crawl' || crawl.result.failed !== 0)
    throw new Error(
      `${library.name}: the crawl failed some files: ${JSON.stringify(crawl.result)}. See ${logs}.`,
    );
  const crawled = Date.parse(crawl.finishedAt ?? '');
  const bursts = (await itemsOf(request, token, 'BurstDetection', library)).find(
    (item) => Date.parse(item.startedAt ?? '') >= crawled,
  );
  if (!bursts) return false;
  if (bursts.result?.kind !== 'BurstDetection' || (requireBurst && bursts.result.created === 0))
    throw new Error(
      `${library.name}: burst detection formed no burst: ${JSON.stringify(bursts.result)}. See ${logs}.`,
    );
  return true;
}

export interface Expectations {
  requireBurst: boolean;
}

export interface Library {
  name: string;
  storageConfigId: string;
}

export async function waitForIngestion(
  request: APIRequestContext,
  token: string,
  libraries: Library[],
  expectations: Expectations,
) {
  const deadline = Date.now() + waitSeconds * 1000;
  let failed = false;
  const wait = async (library: Library) => {
    while (!failed && !(await ingested(request, token, library, expectations))) {
      if (Date.now() > deadline)
        throw new Error(
          `${library.name}'s media library was not ingested in ${String(waitSeconds)} s. See ${logs}.`,
        );
      await pause(1);
    }
  };
  try {
    await Promise.all(libraries.map(wait));
  } catch (error) {
    failed = true;
    throw error;
  }
}

export async function requestCrawl(
  request: APIRequestContext,
  token: string,
  storageConfigId: string,
) {
  const response = await request.post('/api/v1/admin/work-items', {
    headers: bearer(token),
    data: { kind: 'Crawl', storageConfigId },
  });
  expect([200, 201], await response.text()).toContain(response.status());
  return ((await response.json()) as WorkItem).id;
}

export async function finishedWorkItem(request: APIRequestContext, token: string, id: string) {
  let item: WorkItem | undefined;
  await expect
    .poll(
      async () => {
        const response = await request.get(`/api/v1/admin/work-items/${id}`, {
          headers: bearer(token),
        });
        if (response.status() !== 200) throw new Error(await response.text());
        item = (await response.json()) as WorkItem;
        return item.finishedAt;
      },
      { timeout: crawlMilliseconds },
    )
    .not.toBeNull();
  return item as WorkItem;
}
