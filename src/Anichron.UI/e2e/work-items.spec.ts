import type { APIRequestContext } from '@playwright/test';
import type { components } from '../src/api/generated/v1';
import { expectAccessible } from './accessibility';
import { boxOf } from './boxes';
import { admin, bearer, createAccount, signIn, signInPage } from './accounts';
import { text } from './locale';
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
  await page.evaluate(() => Object.assign(window, { notReloaded: true }));

  const { username, storageConfigId } = await createAccount(request);
  if (storageConfigId === undefined) throw new Error('The account has no storage config.');
  const token = await signIn(request, admin.username, admin.password);
  const crawl = await finished(request, token, await requestCrawl(request, token, storageConfigId));

  expect(crawl.status).toBe('Failed');
  const row = done
    .getByRole('listitem')
    .filter({ has: page.locator(`time[datetime="${crawl.finishedAt ?? ''}"]`) });
  const showAll = done.getByRole('button', { name: text('folded.showAll') });
  await expect(async () => {
    if (await showAll.isVisible()) await showAll.click();
    await expect(row).toBeVisible({ timeout: 1000 });
  }).toPass();
  await expect(row.getByRole('img', { name: text('workItems.statuses.Failed') })).toBeVisible();
  await row.getByRole('button', { name: text('workItems.kinds.Crawl'), exact: true }).click();
  await expect(row.getByText(text('workItems.owner', { name: username }))).toBeVisible();
  expect(await page.evaluate(() => 'notReloaded' in window)).toBe(true);

  await expectAccessible(page, { waitForAnimations: false });
});

test('the list of kinds fits the screen, and a tap outside closes it', async ({ page }) => {
  await signInPage(page, admin);
  await page.goto('/admin/work-items');
  await page.getByRole('button', { name: text('workItems.queue.action') }).click();
  const form = page.getByRole('dialog', { name: text('workItems.queue.title') });
  const kind = form.getByRole('button', { name: text('workItems.queue.kind') });
  await kind.click();
  const kinds = page.getByRole('listbox');
  await expect(kinds).toBeVisible();
  await expect
    .poll(() => kinds.evaluate((list) => list.getAnimations({ subtree: true }).length))
    .toBe(0);

  const screen = page.viewportSize();
  if (!screen) throw new Error('The page has no viewport.');
  const { x, y, width, height } = await boxOf(kinds);
  expect(Math.min(x, y)).toBeGreaterThanOrEqual(0);
  expect(x + width).toBeLessThanOrEqual(screen.width);
  expect(y + height).toBeLessThanOrEqual(screen.height);

  await page.mouse.click(screen.width / 2, 5);

  await expect(kinds).toHaveCount(0);
  await kind.click();
  await expect(kinds).toBeVisible();
});

test('a schedule edited on the work items screen keeps its interval', async ({
  page,
}, testInfo) => {
  const kinds = ['TokenCleanup', 'WorkItemRetention', 'BurstDetection', 'CompactPreview'] as const;
  const project = testInfo.config.projects.findIndex(({ name }) => name === testInfo.project.name);
  const kind = kinds[project];
  if (!kind) throw new Error('Two projects would edit the same schedule.');
  const title = text(`workItems.kinds.${kind}`);
  await signInPage(page, admin);
  await page.goto('/admin/work-items');
  const schedules = page.getByRole('region', { name: text('workItems.schedules.title') });
  const row = schedules.getByRole('listitem').filter({ hasText: title });
  const editor = page.getByRole('dialog', {
    name: text('workItems.schedules.edit.title', { kind: title }),
  });
  const days = editor.getByRole('textbox', { name: text('workItems.schedules.edit.days') });
  const hours = editor.getByRole('textbox', { name: text('workItems.schedules.edit.hours') });
  const showAll = async () => {
    await schedules.getByRole('button', { name: text('folded.showAll') }).click();
  };
  const edit = async () => {
    await row
      .getByRole('button', { name: text('workItems.schedules.edit.open', { kind: title }) })
      .click();
    await expect(editor).toBeVisible();
  };
  const save = async (interval: { days: string; hours: string }) => {
    await days.fill(interval.days);
    await hours.fill(interval.hours);
    await hours.press('Tab');
    await editor.getByRole('button', { name: text('workItems.schedules.edit.save') }).click();
    await expect(editor).toHaveCount(0);
  };
  const edited = text('workItems.schedules.everyDaysAndHours', { days: 3, hours: 7 });
  await showAll();
  await edit();
  const before = { days: await days.inputValue(), hours: await hours.inputValue() };

  await save({ days: '3', hours: '7' });

  await expect(row).toContainText(edited);
  await page.reload();
  await showAll();
  await expect(row).toContainText(edited);

  await edit();
  await save(before);
  await expect(row).not.toContainText(edited);
});
