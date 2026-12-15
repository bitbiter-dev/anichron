import type { APIRequestContext } from '@playwright/test';
import type { components } from '../src/api/generated/v1';
import { expectAccessible } from './accessibility';
import { admin, bearer, createAccount, signIn, signInPage } from './accounts';
import { anyCount, text } from './locale';
import { expect, test } from './test';

type WorkItem = components['schemas']['WorkItemDto'];

async function requestCrawl(request: APIRequestContext, token: string, storageConfigId: string) {
  const response = await request.post('/api/v1/admin/work-items', {
    headers: bearer(token),
    data: { kind: 'Crawl', storageConfigId },
  });
  expect([200, 201], await response.text()).toContain(response.status());
  return ((await response.json()) as WorkItem).id;
}

async function finished(request: APIRequestContext, token: string, id: string) {
  let item: WorkItem | undefined;
  await expect
    .poll(async () => {
      const response = await request.get(`/api/v1/admin/work-items/${id}`, {
        headers: bearer(token),
      });
      item = (await response.json()) as WorkItem;
      return item.finishedAt;
    })
    .not.toBeNull();
  return item as WorkItem;
}

test('a requested crawl appears on the work items screen and fails there without a reload', async ({
  page,
  request,
}) => {
  await signInPage(page, admin);
  await page.goto('/admin/work-items');
  const done = page.getByRole('region', { name: text('workItems.sections.finished.title') });
  await done.getByRole('button', { name: anyCount('workItems.sections.finished.showAll') }).click();
  await page.evaluate(() => Object.assign(window, { notReloaded: true }));

  const { username, storageConfigId } = await createAccount(request);
  if (storageConfigId === undefined) throw new Error('The account has no storage config.');
  const token = await signIn(request, admin.username, admin.password);
  const crawl = await finished(request, token, await requestCrawl(request, token, storageConfigId));

  expect(crawl.status).toBe('Failed');
  const row = done
    .getByRole('listitem')
    .filter({ has: page.locator(`time[datetime="${crawl.finishedAt ?? ''}"]`) });
  await expect(row.getByRole('img', { name: text('workItems.statuses.Failed') })).toBeVisible();
  await row.getByRole('button', { name: text('workItems.kinds.Crawl'), exact: true }).click();
  await expect(row.getByText(text('workItems.owner', { name: username }))).toBeVisible();
  expect(await page.evaluate(() => 'notReloaded' in window)).toBe(true);

  await expectAccessible(page, { waitForAnimations: false });
});
