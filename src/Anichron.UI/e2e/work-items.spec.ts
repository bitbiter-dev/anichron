import { expectAccessible } from './accessibility';
import { admin, createAccount, signIn, signInPage } from './accounts';
import { finishedWorkItem, listFinishedWorkItems, requestCrawl } from './ingestion';
import { text } from './locale';
import { expect, test } from './test';

test('a requested crawl appears on the work items screen and fails there without a reload', async ({
  page,
  request,
}) => {
  test.setTimeout(120_000);
  const token = await signIn(request, admin.username, admin.password);
  const [earlier] = await listFinishedWorkItems(request, token);
  if (!earlier) throw new Error('Global setup left no finished work item.');
  await signInPage(page, admin);
  const listed = page.waitForResponse((response) => {
    const { pathname, searchParams } = new URL(response.url());
    return pathname === '/api/v1/admin/work-items' && searchParams.get('group') === 'Finished';
  });
  await page.goto(`/admin/work-items?item=${earlier.id}`);
  await (await listed).finished();
  const done = page.getByRole('region', { name: text('workItems.sections.finished.title') });
  await expect(
    done.getByRole('button', { name: text(`workItems.kinds.${earlier.kind}`), expanded: true }),
  ).toBeVisible();
  await page.evaluate(() => Object.assign(window, { notReloaded: true }));

  const { username, storageConfigId } = await createAccount(request);
  if (storageConfigId === undefined) throw new Error('The account has no storage config.');
  const crawl = await finishedWorkItem(
    request,
    token,
    await requestCrawl(request, token, storageConfigId),
  );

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
