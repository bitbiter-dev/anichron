import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { delay, http, HttpResponse } from 'msw';
import { act } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { components } from '../../../api/generated/v1';
import { storageConfigsKey } from '../../../api/admin/storage-configs';
import { axeResults } from '../../../test/axe';
import { holdExits } from '../../../test/exits';
import {
  adminSession,
  miraSession,
  problemResponse,
  refreshRespondsWith,
  refreshSucceeds,
} from '../../../test/handlers/auth';
import {
  cancelAnswers,
  countsOf,
  inGroups,
  itemId,
  queueWorkAnswers,
  results,
  workItem,
  workItemAnswers,
  workItemCounts,
  workItemEvents,
  workItemPages,
  workersAnswers,
  workSchedulesAnswers,
  type Connection,
  type Listed,
} from '../../../test/handlers/work-items';
import {
  assetIdOf,
  hold,
  memoriesOf,
  memory,
  onThisDayAnswers,
  yearGroup,
} from '../../../test/handlers/flashbacks';
import { storageConfig, storageConfigsAnswers } from '../../../test/handlers/storage-configs';
import { usersAnswer, viewingAdmin } from '../../../test/handlers/users';
import { intoView } from '../../../test/intersections';
import { openMenu } from '../../../test/long-press';
import { type AppOptions, renderApp } from '../../../test/render-app';
import { server } from '../../../test/server';
import { sharedTabs } from '../../../test/tabs';
import { motions } from '../../../test/reduced-motion';
import { becomes } from '../../../test/visibility';
import { advance, user } from '../../../test/time';

type WorkItem = components['schemas']['WorkItemDto'];
type Page = Partial<components['schemas']['WorkItemPageDto']>;

const listCursor = '2026-11-12T12:02:00.123456Z';

let listed: Listed[];
let events: ReturnType<typeof workItemEvents>;

async function opened(count: number): Promise<Connection> {
  await waitFor(() => {
    expect(events.connections.length).toBeGreaterThanOrEqual(count);
  });
  for (let step = 0; step < 10; step++) await advance(0);
  return events.connections[count - 1] as Connection;
}

const lastEventIds = () => events.connections.map(({ lastEventId }) => lastEventId);

async function on(connection: Connection, id: string, item: WorkItem) {
  act(() => {
    connection.send(id, item);
  });
  for (let step = 0; step < 5; step++) await advance(0);
}

const sectionNames = /^(Running and up next|Finished)$/;
const rows = () =>
  screen
    .queryAllByRole('list', { name: sectionNames })
    .flatMap((list) => [...list.children].map((row) => row.firstElementChild)) as HTMLElement[];
const toggleOf = (row: HTMLElement) =>
  within(row)
    .getAllByRole('button')
    .find((button) => button.hasAttribute('aria-expanded')) as HTMLElement;
const kinds = () => rows().map((row) => toggleOf(row).textContent);
const region = (name: string) => screen.getByRole('region', { name });
const countIn = (name: string) =>
  within(region(name)).getByRole('heading', { level: 2 }).parentElement?.lastElementChild
    ?.textContent;
const list = (name: string) => within(region(name)).getByRole('list', { name });
const kindsIn = (name: string) =>
  [...list(name).children].map((row) => toggleOf(row as HTMLElement).textContent);
const finished = (n: number, overrides: Partial<WorkItem> = {}) =>
  workItem(n, { status: 'Succeeded', ...overrides });
const rowOf = (kind: string) =>
  rows().find((row) => toggleOf(row).textContent === kind) as HTMLElement;
const local = (month: number, day: number, hour: number, minute: number, year = 2026) =>
  new Date(year, month - 1, day, hour, minute).toISOString();
const isOpen = (kind: string) => toggleOf(rowOf(kind)).getAttribute('aria-expanded') === 'true';
const closeIn = (kind: string) =>
  within(rowOf(kind)).getByRole('button', { name: new RegExp(`^Close ${kind}, requested`) });
const steps = (kind: string) =>
  within(within(rowOf(kind)).getByRole('list'))
    .getAllByRole('listitem')
    .map((step) =>
      within(step)
        .getAllByText(/./)
        .map((part) => part.textContent.replace(/\s+/g, ' ')),
    );
const reconnecting = () => screen.getByRole('status');
const busy = () => screen.getByRole('main').querySelector('[aria-busy="true"]');

const afters = (group: 'Active' | 'Finished' = 'Active') =>
  listed.filter((list) => list.group === group).map(({ after }) => after);

type Group = 'Active' | 'Finished';

function lists(
  pages:
    Page | ((after: string | null, group: Group) => Page | Response | Promise<Page | Response>),
) {
  server.use(workItemPages(typeof pages === 'function' ? pages : inGroups(pages), listed));
  if (typeof pages !== 'function') server.use(workItemCounts(countsOf(pages.items ?? [])));
}

async function expandAll() {
  for (const stack of screen.queryAllByRole('button', { name: /^Show all/ })) {
    fireEvent.click(stack);
    await advance(1000);
  }
}

async function openList(pages: Page, path = '/admin/work-items', options?: AppOptions) {
  lists(pages);
  const rendered = renderApp(path, options);
  await screen.findByRole('region', { name: 'Running and up next' });
  const stream = await opened(1);
  await expandAll();
  return { ...rendered, stream };
}

beforeEach(() => {
  listed = [];
  events = workItemEvents();
  vi.setSystemTime(new Date('2026-11-12T12:30:00Z'));
  server.use(
    refreshSucceeds(adminSession),
    events.handler,
    workersAnswers([]),
    workSchedulesAnswers([]),
    workItemCounts({ active: 0, finished: 0 }),
    usersAnswer(() => [viewingAdmin]),
    storageConfigsAnswers([]),
  );
});

describe('the work queue', () => {
  it('lists the newest requests, then follows the stream from where the list was read', async () => {
    const { container } = await openList({
      items: [workItem(2, { kind: 'ProxySweep' }), workItem(1, { status: 'Succeeded' })],
      streamFrom: listCursor,
    });

    expect(kinds()).toEqual(['Proxy sweep', 'Crawl']);
    expect(lastEventIds()).toEqual([listCursor]);
    expect(events.connections[0]?.bearer).toBe(`Bearer ${adminSession.accessToken}`);
    expect(listed).toHaveLength(2);
    expect(listed).toEqual(
      expect.arrayContaining([
        { group: 'Active', after: null, bearer: `Bearer ${adminSession.accessToken}` },
        { group: 'Finished', after: null, bearer: `Bearer ${adminSession.accessToken}` },
      ]),
    );
    expect(reconnecting()).toBeEmptyDOMElement();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it.each([
    ['Queued', { status: 'Queued' }],
    ['Running', { status: 'Running' }],
    ['Cancelling', { status: 'Running', cancelRequestedAt: '2026-11-12T12:10:00Z' }],
    ['Succeeded', { status: 'Succeeded', finishedAt: '2026-11-12T12:10:00Z' }],
    [
      'Failed',
      {
        status: 'Failed',
        cancelRequestedAt: '2026-11-12T12:09:00Z',
        finishedAt: '2026-11-12T12:10:00Z',
      },
    ],
    [
      'Cancelled',
      {
        status: 'Cancelled',
        cancelRequestedAt: '2026-11-12T12:09:00Z',
        finishedAt: '2026-11-12T12:10:00Z',
      },
    ],
  ] as const)('shows a %s item by its icon alone', async (status, overrides) => {
    const { container } = await openList({ items: [workItem(1, overrides)] });

    const icon = within(rowOf('Crawl')).getByRole('img', { name: status });
    expect(icon).toBeVisible();
    expect(within(rowOf('Crawl')).queryByText(status)).toBeNull();
    expect(toggleOf(rowOf('Crawl'))).not.toHaveClass('text-accent-on-backdrop');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  const colours = ['text-fg', 'text-fg-muted', 'text-success', 'text-danger'];

  it.each([
    ['Queued', { status: 'Queued' }, 'text-fg-muted'],
    ['Succeeded', { status: 'Succeeded', finishedAt: '2026-11-12T12:10:00Z' }, 'text-success'],
    ['Failed', { status: 'Failed', finishedAt: '2026-11-12T12:10:00Z' }, 'text-danger'],
    ['Cancelled', { status: 'Cancelled', finishedAt: '2026-11-12T12:10:00Z' }, 'text-fg-muted'],
  ] as const)('colours a %s item by its outcome', async (status, overrides, colour) => {
    await openList({ items: [workItem(1, overrides)] });

    const icon = within(rowOf('Crawl')).getByRole('img', { name: status });
    expect(icon).toHaveClass(colour);
    for (const other of colours.filter((c) => c !== colour)) expect(icon).not.toHaveClass(other);
    expect(icon).not.toHaveClass('animate-spin');
  });

  it('spins a running item in the text colour, still under reduced motion', async () => {
    await openList({ items: [workItem(1, { status: 'Running' })] });

    const icon = within(rowOf('Crawl')).getByRole('img', { name: 'Running' });
    expect(icon).toHaveClass('lucide-loader-circle', 'text-fg', 'animate-spin');
    expect(icon).toHaveClass('motion-reduce:animate-none');
    expect(icon).not.toHaveClass('text-fg-muted');
  });

  it('shows a cancelling item as the running icon, still', async () => {
    await openList({
      items: [workItem(1, { status: 'Running', cancelRequestedAt: '2026-11-12T12:10:00Z' })],
    });

    const icon = within(rowOf('Crawl')).getByRole('img', { name: 'Cancelling' });
    expect(icon).toHaveClass('lucide-loader-circle', 'text-fg');
    expect(icon).not.toHaveClass('animate-spin');
    expect(icon).not.toHaveClass('text-fg-muted');
  });

  it('shows how far a running item with a total has got', async () => {
    const { container } = await openList({
      items: [workItem(1, { status: 'Running', progress: { done: 12, total: 40 } })],
    });

    const bar = within(rowOf('Crawl')).getByRole('progressbar');
    expect(bar).toHaveAttribute('aria-valuenow', '12');
    expect(bar).toHaveAttribute('aria-valuemax', '40');
    expect(bar.firstElementChild).toHaveStyle({ width: '30%' });
    expect(within(rowOf('Crawl')).getByText('12 of 40')).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('shows a running item with nothing to do as not under way', async () => {
    await openList({
      items: [workItem(1, { status: 'Running', progress: { done: 0, total: 0 } })],
    });

    const bar = within(rowOf('Crawl')).getByRole('progressbar');
    expect(bar.firstElementChild).toHaveStyle({ width: '0%' });
    expect(within(rowOf('Crawl')).getByText('0 of 0')).toBeVisible();
  });

  it('shows a running item with no total as under way, without a count', async () => {
    await openList({
      items: [workItem(1, { status: 'Running', progress: { done: 7, total: null } })],
    });

    expect(within(rowOf('Crawl')).getByRole('progressbar')).not.toHaveAttribute('aria-valuenow');
    expect(within(rowOf('Crawl')).queryByText(/ of /)).toBeNull();
  });

  it.each([
    ['queued', { status: 'Queued', progress: { done: 0, total: 40 } }],
    [
      'finished',
      {
        status: 'Succeeded',
        finishedAt: '2026-11-12T12:10:00Z',
        progress: { done: 40, total: 40 },
      },
    ],
  ] as const)('shows no bar on a %s item', async (_, overrides) => {
    await openList({ items: [workItem(1, overrides)] });

    expect(within(rowOf('Crawl')).queryByRole('progressbar')).toBeNull();
    expect(within(rowOf('Crawl')).queryByText(/ of /)).toBeNull();
  });

  it('dates a waiting or running item by its request, and a finished one by its end', async () => {
    await openList({
      items: [
        workItem(3, { kind: 'ProxySweep', requestedAt: local(11, 12, 21, 41) }),
        workItem(2, {
          kind: 'TokenCleanup',
          status: 'Running',
          requestedAt: local(11, 12, 8, 5),
          startedAt: local(11, 12, 9, 0),
        }),
        workItem(1, {
          status: 'Failed',
          requestedAt: local(11, 10, 8, 0),
          startedAt: local(11, 10, 8, 1),
          finishedAt: local(11, 11, 0, 7),
        }),
      ],
    });

    expect(within(rowOf('Proxy sweep')).getByText('Nov 12, 9:41 PM')).toBeVisible();
    expect(within(rowOf('Token cleanup')).getByText('Nov 12, 8:05 AM')).toBeVisible();
    expect(within(rowOf('Crawl')).getByText('Nov 11, 12:07 AM')).toBeVisible();
  });

  it('dates an item in the device locale, with its 24-hour clock', async () => {
    await openList(
      { items: [workItem(1, { requestedAt: local(11, 12, 21, 41) })] },
      '/admin/work-items',
      { dateLocale: 'en-GB' },
    );

    expect(within(rowOf('Crawl')).getByText('12 Nov, 21:41')).toBeVisible();
  });

  it('dates an item of another year with its year', async () => {
    await openList({ items: [workItem(1, { requestedAt: local(12, 31, 23, 59, 2025) })] });

    expect(within(rowOf('Crawl')).getByText('Dec 31, 2025, 11:59 PM')).toBeVisible();
  });

  it('shows placeholders, busy, while the list loads, and the list in their place', async () => {
    const page = hold();
    lists(async (_, group) => {
      if (group === 'Finished') return {};
      await page.until;
      return { items: [workItem(1)] };
    });
    const { container } = renderApp('/admin/work-items');
    await vi.waitFor(() => {
      expect(afters()).toHaveLength(1);
    });
    await advance(1000);

    expect(busy()).not.toBeNull();
    expect(screen.queryByRole('list', { name: 'Running and up next' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Crawl' })).toBeNull();
    expect(within(region('Running and up next')).queryByText('Nothing here yet.')).toBeNull();
    expect(events.connections).toHaveLength(0);
    expect(reconnecting()).toBeEmptyDOMElement();
    expect(await axeResults(container)).toHaveNoViolations();

    page.release();

    expect(await screen.findByRole('button', { name: 'Crawl' })).toBeVisible();
    expect(busy()).toBeNull();
  });

  it('starts reading the list while the screen is still on its way', async () => {
    lists({ items: [workItem(1)] });
    const { router } = renderApp('/admin');
    await screen.findByRole('link', { name: /^Work queue/ });

    const counted: (string | null)[] = [];
    server.use(workItemCounts({ active: 1, finished: 0 }, counted));

    await act(() => router.preloadRoute({ to: '/admin/work-items' }));
    await advance(0);

    expect(afters()).toEqual([null]);
    expect(afters('Finished')).toEqual([null]);
    expect(counted).toEqual([`Bearer ${adminSession.accessToken}`]);
  });

  it('loads older finished items only once unfolded, as the list scrolls near its end, with a placeholder meanwhile, and stops after the last', async () => {
    const next = hold();
    server.use(workItemCounts({ active: 0, finished: 6 }));
    lists(async (after, group) => {
      if (group === 'Active') return {};
      if (after === null)
        return { items: [finished(9), finished(8), finished(7), finished(6)], next: 'batch2' };
      await next.until;
      return { items: [finished(5), finished(2, { kind: 'ProxySweep' })] };
    });
    renderApp('/admin/work-items');
    const toggle = await within(await screen.findByRole('region', { name: 'Finished' })).findByRole(
      'button',
      { name: 'Show all' },
    );
    intoView();
    await advance(1000);
    expect(afters('Finished')).toEqual([null]);

    fireEvent.click(toggle);
    await advance(0);
    expect(list('Finished').nextElementSibling?.querySelector('.skeleton')).not.toBeNull();
    next.release();
    expect(await screen.findByRole('button', { name: 'Proxy sweep' })).toBeVisible();
    expect(kindsIn('Finished')).toEqual([
      'Crawl',
      'Crawl',
      'Crawl',
      'Crawl',
      'Crawl',
      'Proxy sweep',
    ]);
    expect(screen.getByRole('main').querySelector('.skeleton')).toBeNull();
    intoView();
    await advance(0);

    expect(afters('Finished')).toEqual([null, 'batch2']);
    expect(afters('Active')).toEqual([null]);
  });

  it('loads older items of a section too short to fold as the list scrolls near its end', async () => {
    server.use(workItemCounts({ active: 0, finished: 3 }));
    lists((after, group) => {
      if (group === 'Active') return {};
      if (after === null) return { items: [finished(4), finished(3)], next: 'batch2' };
      return { items: [finished(2, { kind: 'ProxySweep' })] };
    });
    renderApp('/admin/work-items');
    await within(await screen.findByRole('region', { name: 'Finished' })).findAllByRole('button', {
      name: 'Crawl',
    });
    expect(screen.queryByRole('button', { name: /^Show all/ })).toBeNull();

    intoView();

    expect(await screen.findByRole('button', { name: 'Proxy sweep' })).toBeVisible();
    expect(afters('Finished')).toEqual([null, 'batch2']);
  });

  it('loads no further finished items once folded again', async () => {
    const third = hold();
    server.use(workItemCounts({ active: 0, finished: 9 }));
    lists(async (after, group) => {
      if (group === 'Active') return {};
      if (after === null)
        return { items: [finished(9), finished(8), finished(7), finished(6)], next: 'batch2' };
      await third.until;
      return { items: [finished(5)], next: 'batch3' };
    });
    renderApp('/admin/work-items');
    const toggle = await within(await screen.findByRole('region', { name: 'Finished' })).findByRole(
      'button',
      { name: 'Show all' },
    );
    fireEvent.click(toggle);
    intoView();
    await advance(0);
    expect(afters('Finished')).toEqual([null, 'batch2']);

    fireEvent.click(toggle);
    third.release();
    await advance(1000);
    intoView();
    await advance(1000);

    expect(afters('Finished')).toEqual([null, 'batch2']);
  });

  it('offers Try again at the end when the next batch cannot load, and does not retry on its own', async () => {
    let failing = true;
    server.use(workItemCounts({ active: 0, finished: 2 }));
    lists((after, group) => {
      if (group === 'Active') return {};
      if (after === null) return { items: [finished(2)], next: 'batch2' };
      return failing
        ? HttpResponse.json({ status: 500 }, { status: 500 })
        : { items: [finished(1, { kind: 'ProxySweep' })] };
    });
    renderApp('/admin/work-items');
    await within(await screen.findByRole('region', { name: 'Finished' })).findByRole('button', {
      name: 'Crawl',
    });
    intoView();
    await advance(10_000);

    expect(await screen.findByText("Couldn't load more of the work queue.")).toBeVisible();
    expect(screen.getByRole('button', { name: 'Crawl' })).toBeVisible();
    expect(screen.queryByText("Couldn't load the work queue.")).toBeNull();
    const tries = listed.length;
    intoView();
    await advance(10_000);
    expect(listed).toHaveLength(tries);

    failing = false;
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('button', { name: 'Proxy sweep' })).toBeVisible();
    expect(screen.queryByText("Couldn't load more of the work queue.")).toBeNull();
  });

  it('says so when a section is empty', async () => {
    const { container } = await openList({ items: [] });

    expect(within(region('Running and up next')).getByText('Nothing here yet.')).toBeVisible();
    expect(within(region('Finished')).getByText('Nothing here yet.')).toBeVisible();
    expect(screen.queryByRole('button', { name: /^Show all/ })).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('says it cannot reach the server, and lists again on retry', async () => {
    let answers = 0;
    lists((_, group) => {
      if (group === 'Finished') return {};
      return ++answers <= 4
        ? problemResponse(503, 'service_unavailable')
        : { items: [workItem(1)] };
    });
    renderApp('/admin/work-items');

    expect(
      await screen.findByText(
        "Can't reach Anichron. Check your connection.",
        {},
        { timeout: 60_000 },
      ),
    ).toBeVisible();
    await advance(10_000);
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByRole('button', { name: 'Crawl' })).toBeVisible();
  });

  it('says the list failed for any other refusal, in each section', async () => {
    lists(() => HttpResponse.json({ status: 500 }, { status: 500 }));
    renderApp('/admin/work-items');

    await waitFor(
      () => {
        expect(screen.getAllByText("Couldn't load the work queue.")).toHaveLength(2);
      },
      { timeout: 60_000 },
    );
  });

  it('has no page of its own for an item', async () => {
    lists({ items: [workItem(1)] });
    renderApp(`/admin/work-items/${itemId(1)}`);

    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeVisible();
  });
});

describe('an event', () => {
  it('moves its row along', async () => {
    const { stream } = await openList({
      items: [workItem(1), workItem(0, { kind: 'ProxySweep' })],
    });

    await on(
      stream,
      '2026-11-12T12:05:00Z',
      workItem(1, {
        status: 'Running',
        updatedAt: '2026-11-12T12:05:00Z',
        progress: { done: 4, total: 9 },
      }),
    );

    expect(await within(rowOf('Crawl')).findByRole('img', { name: 'Running' })).toBeVisible();
    expect(within(rowOf('Crawl')).getByText('4 of 9')).toBeVisible();
    expect(kinds()).toEqual(['Crawl', 'Proxy sweep']);
  });

  it('changes nothing when it is older than what is shown', async () => {
    const { stream } = await openList({
      items: [workItem(1, { status: 'Running', updatedAt: '2026-11-12T12:05:00.5Z' })],
    });

    await on(stream, 'a', workItem(1, { status: 'Queued', updatedAt: '2026-11-12T12:05:00.123Z' }));
    await on(stream, 'b', workItem(1, { status: 'Queued', updatedAt: '2026-11-12T12:05:00Z' }));
    await on(
      stream,
      'c',
      workItem(1, { status: 'Queued', updatedAt: '2026-11-12T12:04:59.9999999Z' }),
    );
    await advance(0);

    expect(within(rowOf('Crawl')).getByRole('img', { name: 'Running' })).toBeVisible();
  });

  it('wins over what is shown when it was updated in the same instant', async () => {
    const { stream } = await openList({
      items: [workItem(1, { status: 'Running', updatedAt: '2026-11-12T12:05:00.5Z' })],
    });

    await on(
      stream,
      'a',
      workItem(1, { status: 'Succeeded', updatedAt: '2026-11-12T12:05:00.5Z' }),
    );

    expect(await within(rowOf('Crawl')).findByRole('img', { name: 'Succeeded' })).toBeVisible();
  });

  it('is ordered by the microsecond, not the millisecond', async () => {
    const { stream } = await openList({ items: [workItem(1)] });

    await on(
      stream,
      'a',
      workItem(1, { status: 'Succeeded', updatedAt: '2026-11-12T12:05:00.123457Z' }),
    );
    await on(
      stream,
      'b',
      workItem(1, { status: 'Running', updatedAt: '2026-11-12T12:05:00.123456Z' }),
    );
    await advance(0);

    expect(within(rowOf('Crawl')).getByRole('img', { name: 'Succeeded' })).toBeVisible();
  });

  it('adds a request to Running and up next in its place', async () => {
    const { stream } = await openList({
      items: [
        workItem(2, { kind: 'Crawl' }),
        workItem(4, { kind: 'BurstDetection' }),
        workItem(5, { kind: 'ProxySweep' }),
      ],
    });

    await on(stream, 'a', workItem(3, { kind: 'TokenCleanup' }));
    await on(
      stream,
      'b',
      workItem(6, { kind: 'ProxyDeletion', requestedAt: '2026-11-12T12:04:30.25Z' }),
    );
    await on(stream, 'c', workItem(4, { kind: 'AssetPurge', id: itemId(40) }));

    await expandAll();
    expect(kindsIn('Running and up next')).toEqual([
      'Crawl',
      'Token cleanup',
      'Burst detection',
      'Purge',
      'Proxy deletion',
      'Proxy sweep',
    ]);
  });

  it('puts a running item before every queued one, oldest request first', async () => {
    const { stream } = await openList({
      items: [
        workItem(7, { kind: 'ProxySweep', status: 'Running' }),
        workItem(2, { kind: 'Crawl' }),
        workItem(4, { kind: 'BurstDetection' }),
      ],
    });

    await on(
      stream,
      'a',
      workItem(4, { kind: 'BurstDetection', status: 'Running', updatedAt: '2026-11-12T12:20:00Z' }),
    );
    await on(stream, 'b', workItem(9, { kind: 'TokenCleanup', status: 'Running' }));
    await on(stream, 'c', workItem(7, { id: itemId(70), kind: 'AssetPurge', status: 'Running' }));

    await expandAll();
    expect(kindsIn('Running and up next')).toEqual([
      'Burst detection',
      'Proxy sweep',
      'Purge',
      'Token cleanup',
      'Crawl',
    ]);
  });

  it('breaks a tie in request time by id, smaller first', async () => {
    const { stream } = await openList({ items: [workItem(4, { kind: 'BurstDetection' })] });

    await on(stream, 'a', workItem(4, { id: itemId(6), kind: 'ProxySweep' }));
    await on(stream, 'b', workItem(4, { id: itemId(2), kind: 'TokenCleanup' }));

    expect(kindsIn('Running and up next')).toEqual([
      'Token cleanup',
      'Burst detection',
      'Proxy sweep',
    ]);
  });

  it('orders by request time before id', async () => {
    const { stream } = await openList({ items: [workItem(2, { kind: 'BurstDetection' })] });

    await on(stream, 'a', workItem(5, { id: itemId(1), kind: 'TokenCleanup' }));

    expect(kindsIn('Running and up next')).toEqual(['Burst detection', 'Token cleanup']);
  });

  it('puts a running item before a queued one requested earlier', async () => {
    const { stream } = await openList({
      items: [workItem(2), workItem(3, { kind: 'AssetPurge' })],
    });

    await on(stream, 'a', workItem(5, { kind: 'TokenCleanup', status: 'Running' }));
    await on(stream, 'b', workItem(1, { kind: 'ProxySweep' }));

    expect(kindsIn('Running and up next')).toEqual([
      'Token cleanup',
      'Proxy sweep',
      'Crawl',
      'Purge',
    ]);
  });

  it('moves a finishing item from Running and up next to Finished, latest finish first', async () => {
    const { stream, container } = await openList({
      items: [
        workItem(5, { kind: 'BurstDetection', status: 'Running' }),
        workItem(6, { kind: 'ProxySweep' }),
        finished(3, { finishedAt: '2026-11-12T12:20:00Z' }),
        finished(2, { kind: 'TokenCleanup', finishedAt: '2026-11-12T12:10:00Z' }),
      ],
    });

    await on(
      stream,
      'a',
      workItem(5, {
        kind: 'BurstDetection',
        status: 'Succeeded',
        updatedAt: '2026-11-12T12:15:00Z',
        finishedAt: '2026-11-12T12:15:00Z',
      }),
    );

    expect(kindsIn('Running and up next')).toEqual(['Proxy sweep']);
    expect(kindsIn('Finished')).toEqual(['Crawl', 'Burst detection', 'Token cleanup']);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('adds a queued item while older finished items are still to load', async () => {
    lists((_, group) =>
      group === 'Active'
        ? { items: [workItem(1)] }
        : { items: [finished(5, { kind: 'ProxySweep' }), finished(3)], next: 'batch2' },
    );
    renderApp('/admin/work-items');
    const stream = await opened(1);
    await expandAll();

    await on(stream, 'a', workItem(8, { kind: 'TokenCleanup' }));
    await on(stream, 'b', workItem(1, { status: 'Running', updatedAt: '2026-11-12T12:20:00Z' }));

    expect(kindsIn('Running and up next')).toEqual(['Crawl', 'Token cleanup']);
    expect(kindsIn('Finished')).toEqual(['Proxy sweep', 'Crawl']);
  });

  it('orders finished items by finish, then id, to the microsecond', async () => {
    const { stream } = await openList({
      items: [
        finished(1, { kind: 'TokenCleanup', finishedAt: '2026-11-12T12:20:00.123456Z' }),
        finished(2, { finishedAt: '2026-11-12T12:20:00.123Z' }),
      ],
    });

    await on(
      stream,
      'a',
      finished(3, { kind: 'ProxySweep', finishedAt: '2026-11-12T12:20:00.123Z' }),
    );
    await on(
      stream,
      'b',
      finished(0, { kind: 'AssetPurge', finishedAt: '2026-11-12T12:20:00.1234561Z' }),
    );

    expect(kindsIn('Finished')).toEqual(['Purge', 'Token cleanup', 'Proxy sweep', 'Crawl']);
  });

  it('leaves a finished item past the loaded finished items to the batch that will hold it', async () => {
    const { stream } = await openList({
      items: [finished(5, { kind: 'ProxySweep' }), finished(3)],
      next: 'batch2',
    });

    await on(stream, 'a', finished(2, { kind: 'TokenCleanup' }));
    await on(stream, 'b', finished(3, { kind: 'BurstDetection', id: itemId(0) }));
    await on(stream, 'c', finished(4, { kind: 'AssetPurge' }));
    await advance(0);

    expect(kindsIn('Finished')).toEqual(['Proxy sweep', 'Purge', 'Crawl']);
  });

  it('adds a request in a later batch to that batch, in its place', async () => {
    server.use(workItemCounts({ active: 4, finished: 0 }));
    lists((after, group) => {
      if (group === 'Finished') return {};
      if (after === null) return { items: [workItem(1, { kind: 'ProxySweep' })], next: 'batch2' };
      return after === 'batch2'
        ? { items: [workItem(2), workItem(5, { kind: 'BurstDetection' })], next: 'batch3' }
        : {};
    });
    renderApp('/admin/work-items');
    const stream = await opened(1);
    intoView();
    await screen.findByRole('button', { name: 'Burst detection' });

    await on(stream, 'a', workItem(3, { kind: 'TokenCleanup' }));

    expect(kinds()).toEqual(['Proxy sweep', 'Crawl', 'Token cleanup', 'Burst detection']);
  });

  it('moves a row in a later batch along', async () => {
    lists((after, group) => {
      if (group === 'Finished') return {};
      return after === null
        ? { items: [workItem(1, { kind: 'ProxySweep' })], next: 'batch2' }
        : { items: [workItem(5)] };
    });
    renderApp('/admin/work-items');
    const stream = await opened(1);
    intoView();
    await screen.findByRole('button', { name: 'Crawl' });

    await on(stream, 'a', workItem(5, { status: 'Running', updatedAt: '2026-11-12T12:10:00Z' }));

    expect(await within(rowOf('Crawl')).findByRole('img', { name: 'Running' })).toBeVisible();
    expect(kinds()).toEqual(['Crawl', 'Proxy sweep']);
  });

  it('adds the first request to an empty queue', async () => {
    await openList({ items: [] });

    await on(events.connections[0] as Connection, 'a', workItem(1));

    expect(await screen.findByRole('button', { name: 'Crawl' })).toBeVisible();
    expect(within(region('Running and up next')).queryByText('Nothing here yet.')).toBeNull();
  });

  it('leaves a request past the loaded batches to the batch that will hold it', async () => {
    const { stream } = await openList({
      items: [workItem(1, { kind: 'ProxySweep' }), workItem(3, { kind: 'BurstDetection' })],
      next: 'batch2',
    });

    await on(stream, 'a', workItem(4, { kind: 'TokenCleanup' }));
    await on(stream, 'b', workItem(3, { kind: 'Crawl', id: itemId(90) }));
    await advance(0);

    expect(kinds()).toEqual(['Proxy sweep', 'Burst detection']);
  });

  it('adds a request within the loaded batches while more are still to load', async () => {
    const { stream } = await openList({
      items: [
        workItem(1, { kind: 'ProxySweep' }),
        workItem(3),
        workItem(5, { kind: 'BurstDetection' }),
      ],
      next: 'batch2',
    });

    await on(stream, 'a', workItem(4, { kind: 'TokenCleanup' }));

    expect(kinds()).toEqual(['Proxy sweep', 'Crawl', 'Token cleanup', 'Burst detection']);
  });

  it('adds a request newer than every other to the end once the whole list is loaded', async () => {
    const { stream } = await openList({
      items: [workItem(1, { kind: 'ProxySweep' }), workItem(3, { kind: 'BurstDetection' })],
    });

    await on(stream, 'a', workItem(4, { kind: 'TokenCleanup' }));

    expect(kinds()).toEqual(['Proxy sweep', 'Burst detection', 'Token cleanup']);
  });

  it('is not overwritten by a batch that was read before it', async () => {
    let answerBatchTwo: (page: Page) => void = () => undefined;
    lists((after, group) => {
      if (group === 'Finished') return {};
      return after === null
        ? { items: [workItem(1)], next: 'batch2' }
        : new Promise<Page>((resolve) => {
            answerBatchTwo = resolve;
          });
    });
    renderApp('/admin/work-items');
    const stream = await opened(1);
    intoView();
    await advance(0);

    await on(stream, 'a', workItem(9, { status: 'Running', updatedAt: '2026-11-12T12:20:00Z' }));
    answerBatchTwo({ items: [workItem(9)] });

    expect(await screen.findByRole('img', { name: 'Running' })).toBeVisible();
  });

  it('keeps the newest of several events for items in a batch still being read', async () => {
    let answerBatchTwo: (page: Page) => void = () => undefined;
    lists((after, group) => {
      if (group === 'Finished') return {};
      return after === null
        ? { items: [workItem(1, { kind: 'TokenCleanup' })], next: 'batch2' }
        : new Promise<Page>((resolve) => {
            answerBatchTwo = resolve;
          });
    });
    renderApp('/admin/work-items');
    const stream = await opened(1);
    intoView();
    await advance(0);

    await on(stream, 'a', workItem(8, { status: 'Running', updatedAt: '2026-11-12T12:20:00Z' }));
    await on(stream, 'b', workItem(8, { status: 'Queued', updatedAt: '2026-11-12T12:10:00Z' }));
    await on(
      stream,
      'c',
      workItem(9, { kind: 'ProxySweep', status: 'Running', updatedAt: '2026-11-12T12:21:00Z' }),
    );
    answerBatchTwo({ items: [workItem(8), workItem(9, { kind: 'ProxySweep' })] });

    await screen.findByRole('button', { name: 'Proxy sweep' });
    expect(within(rowOf('Crawl')).getByRole('img', { name: 'Running' })).toBeVisible();
    expect(within(rowOf('Proxy sweep')).getByRole('img', { name: 'Running' })).toBeVisible();
  });

  it('keeps what it changed in loaded batches while the next batch loads', async () => {
    const next = hold();
    server.use(workItemCounts({ active: 3, finished: 0 }));
    lists(async (after, group) => {
      if (group === 'Finished') return {};
      if (after === null)
        return { items: [workItem(1, { kind: 'ProxySweep' }), workItem(5)], next: 'batch2' };
      await next.until;
      return { items: [workItem(8, { kind: 'BurstDetection' })] };
    });
    renderApp('/admin/work-items');
    const stream = await opened(1);
    await expandAll();
    intoView();
    await advance(0);

    await on(stream, 'a', workItem(5, { status: 'Running', updatedAt: '2026-11-12T12:20:00Z' }));
    await on(stream, 'b', workItem(7, { kind: 'TokenCleanup' }));
    next.release();

    expect(await screen.findByRole('button', { name: 'Burst detection' })).toBeVisible();
    expect(kinds()).toEqual(['Crawl', 'Proxy sweep', 'Token cleanup', 'Burst detection']);
    expect(within(rowOf('Crawl')).getByRole('img', { name: 'Running' })).toBeVisible();
  });
});

describe('a folded band', () => {
  const fold = (name: string) => within(region(name)).getByRole('button', { name: /^Show / });
  const queued = (n: number) =>
    Array.from({ length: n }, (_, at) =>
      workItem(at + 1, { kind: at % 2 ? 'TokenCleanup' : 'Crawl' }),
    );

  async function openBands(page: Page, counts?: { active: number; finished: number }) {
    lists(page);
    if (counts) server.use(workItemCounts(counts));
    const rendered = renderApp('/admin/work-items');
    await screen.findByRole('region', { name: 'Running and up next' });
    await opened(1);
    await advance(0);
    return rendered;
  }

  it('shows the first four of a section, counted in its heading, with Show all', async () => {
    const { container } = await openBands({ items: queued(6) });

    expect(kindsIn('Running and up next')).toEqual([
      'Crawl',
      'Token cleanup',
      'Crawl',
      'Token cleanup',
    ]);
    expect(countIn('Running and up next')).toBe('6');
    expect(fold('Running and up next')).toHaveTextContent('Show all');
    expect(fold('Running and up next')).toHaveAttribute('aria-expanded', 'false');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('counts the whole section in its heading, beyond the rows read so far', async () => {
    await openBands(
      {
        items: [
          workItem(3, { kind: 'ProxySweep', status: 'Failed', finishedAt: '2026-11-12T12:20:00Z' }),
          workItem(5, { status: 'Succeeded', finishedAt: '2026-11-12T12:10:00Z' }),
        ],
        next: 'batch2',
      },
      { active: 0, finished: 15 },
    );

    expect(countIn('Finished')).toBe('15');
    expect(kindsIn('Finished')).toEqual(['Proxy sweep', 'Crawl']);
    expect(fold('Finished')).toHaveTextContent('Show all');
  });

  it('shows a short section whole, without Show all', async () => {
    await openBands({ items: [...queued(4), workItem(9, { status: 'Succeeded' })] });

    expect(screen.queryByRole('button', { name: /^Show all/ })).toBeNull();
    expect(kindsIn('Running and up next')).toHaveLength(4);
    expect(kindsIn('Finished')).toEqual(['Crawl']);
  });

  it('folds nothing while its list cannot be read, whatever the counts say', async () => {
    lists(() => HttpResponse.json({ status: 500 }, { status: 500 }));
    server.use(workItemCounts({ active: 5, finished: 6 }));
    renderApp('/admin/work-items');
    await screen.findByRole('region', { name: 'Running and up next' });
    await advance(60_000);

    expect(screen.getAllByText("Couldn't load the work queue.")).toHaveLength(2);
    expect(screen.queryByRole('list', { name: 'Running and up next' })).toBeNull();
    expect(screen.queryByRole('button', { name: /^Show all/ })).toBeNull();
  });

  it('unfolds on a tap and folds again with Show fewer, the same button keeping the focus', async () => {
    const { container } = await openBands({ items: queued(6) });
    const toggle = fold('Running and up next');

    await user().click(toggle);

    expect(kindsIn('Running and up next')).toHaveLength(6);
    expect(isOpen('Crawl')).toBe(false);
    expect(toggle).toHaveTextContent('Show fewer');
    expect(toggle).toHaveAttribute('aria-expanded', 'true');
    expect(toggle).toHaveFocus();
    expect(await axeResults(container)).toHaveNoViolations();

    await user().click(toggle);

    expect(kindsIn('Running and up next')).toHaveLength(4);
    expect(toggle).toHaveTextContent('Show all');
    expect(toggle).toHaveFocus();
  });

  it('unfolds only its own section', async () => {
    await openBands({
      items: [
        ...queued(5),
        ...[11, 12, 13, 14, 15].map((n) => workItem(n, { status: 'Succeeded' })),
      ],
    });

    fireEvent.click(fold('Finished'));
    await advance(0);

    expect(kindsIn('Finished')).toHaveLength(5);
    expect(kindsIn('Running and up next')).toHaveLength(4);
  });

  it('starts folded on every visit', async () => {
    const { router } = await openBands({ items: queued(5) });
    fireEvent.click(fold('Running and up next'));
    await advance(0);

    await act(() => router.navigate({ to: '/settings' }));
    await act(() => router.navigate({ to: '/admin/work-items' }));
    await screen.findByRole('region', { name: 'Running and up next' });
    await opened(2);
    await advance(0);

    expect(fold('Running and up next')).toHaveAttribute('aria-expanded', 'false');
    expect(kindsIn('Running and up next')).toHaveLength(4);
  });

  it('counts again when an item joins, leaves or moves between sections, but not on progress', async () => {
    let counted = 0;
    let counts = { active: 2, finished: 0 };
    server.use(
      workItemCounts(() => {
        counted++;
        return counts;
      }),
    );
    lists((_, group) =>
      group === 'Active'
        ? { items: [workItem(1, { status: 'Running' }), workItem(2, { kind: 'TokenCleanup' })] }
        : {},
    );
    renderApp('/admin/work-items');
    const stream = await opened(1);
    await advance(0);
    expect(counted).toBe(1);
    expect(countIn('Running and up next')).toBe('2');

    await on(stream, 'a', workItem(1, { status: 'Running', progress: { done: 5, total: 9 } }));
    expect(counted).toBe(1);

    counts = { active: 1, finished: 1 };
    await on(stream, 'b', workItem(1, { status: 'Succeeded', updatedAt: '2026-11-12T12:20:00Z' }));
    await advance(0);

    expect(counted).toBe(2);
    expect(countIn('Running and up next')).toBe('1');
    expect(countIn('Finished')).toBe('1');
    expect(kindsIn('Finished')).toEqual(['Crawl']);
    expect(kindsIn('Running and up next')).toEqual(['Token cleanup']);

    counts = { active: 2, finished: 1 };
    await on(stream, 'c', workItem(8, { kind: 'ProxySweep' }));
    await advance(0);

    expect(counted).toBe(3);
    expect(countIn('Running and up next')).toBe('2');
  });

  it('counts by the rows while the counts cannot be read', async () => {
    server.use(workItemCounts(() => problemResponse(500, 'internal')));
    lists({ items: queued(5) });
    renderApp('/admin/work-items');
    await opened(1);
    await advance(0);

    expect(countIn('Running and up next')).toBe('5');
    expect(fold('Running and up next')).toHaveTextContent('Show all');
  });
});

describe('the stream', () => {
  it('reconnects a second after it ends, from the last event it saw', async () => {
    const { stream } = await openList({ items: [workItem(1)], streamFrom: listCursor });
    await on(stream, '2026-11-12T12:06:00Z', workItem(1, { updatedAt: '2026-11-12T12:06:00Z' }));
    act(() => {
      stream.end();
    });

    await advance(999);
    expect(events.connections).toHaveLength(1);
    expect(reconnecting()).toHaveTextContent('Reconnecting…');
    await advance(1);
    await opened(2);

    expect(lastEventIds()).toEqual([listCursor, '2026-11-12T12:06:00Z']);
    expect(reconnecting()).toBeEmptyDOMElement();
  });

  it('keeps the last event id when an event carries none', async () => {
    const { stream } = await openList({ items: [workItem(1)], streamFrom: listCursor });
    act(() => {
      stream.write(`event: work-item\ndata: ${JSON.stringify(workItem(1))}\n\n`);
      stream.drop();
    });
    await advance(1000);
    await opened(2);

    expect(lastEventIds()).toEqual([listCursor, listCursor]);
  });

  it('backs off, doubling up to half a minute, while the server cannot be reached', async () => {
    events = workItemEvents([
      () => problemResponse(503, 'service_unavailable'),
      () => problemResponse(503, 'service_unavailable'),
      () => problemResponse(503, 'service_unavailable'),
      () => problemResponse(503, 'service_unavailable'),
      () => problemResponse(503, 'service_unavailable'),
      () => problemResponse(503, 'service_unavailable'),
      () => problemResponse(503, 'service_unavailable'),
    ]);
    server.use(events.handler);
    lists({ items: [workItem(1)] });
    renderApp('/admin/work-items');
    await screen.findByRole('list', { name: 'Running and up next' });
    await opened(1);

    for (const [count, wait] of [
      [2, 1000],
      [3, 2000],
      [4, 4000],
      [5, 8000],
      [6, 16_000],
      [7, 30_000],
      [8, 30_000],
    ] as const) {
      await advance(wait - 1);
      expect(events.connections).toHaveLength(count - 1);
      await advance(1);
      await opened(count);
    }
    expect(reconnecting()).toBeEmptyDOMElement();
  });

  it('starts the backoff again once it connects', async () => {
    events = workItemEvents([() => problemResponse(503, 'service_unavailable')]);
    server.use(events.handler);
    lists({ items: [workItem(1)] });
    renderApp('/admin/work-items');
    await screen.findByRole('list', { name: 'Running and up next' });
    await opened(1);
    await advance(1000);
    const stream = await opened(2);
    act(() => {
      stream.write(': open\n\n');
    });
    await advance(0);

    act(() => {
      stream.drop();
    });
    await advance(999);
    expect(events.connections).toHaveLength(2);
    await advance(1);
    await opened(3);
  });

  it('reconnects a second after the network fails', async () => {
    events = workItemEvents([() => HttpResponse.error()]);
    server.use(events.handler);
    lists({ items: [workItem(1)] });
    renderApp('/admin/work-items');
    await screen.findByRole('list', { name: 'Running and up next' });
    await opened(1);

    await advance(999);
    expect(events.connections).toHaveLength(1);
    await advance(1);
    await opened(2);
  });

  it('keeps saying it is reconnecting when a stream closed mid-wait is followed by another', async () => {
    events = workItemEvents([undefined, () => problemResponse(503, 'service_unavailable')]);
    server.use(events.handler);
    const { stream } = await openList({ items: [workItem(1)] });
    act(() => {
      stream.write(': open\n\n');
      stream.drop();
    });
    await advance(500);
    expect(reconnecting()).toHaveTextContent('Reconnecting…');

    act(() => {
      becomes('hidden');
    });
    await advance(0);
    expect(reconnecting()).toBeEmptyDOMElement();
    await advance(100);
    act(() => {
      becomes('visible');
    });
    await opened(2);
    expect(reconnecting()).toHaveTextContent('Reconnecting…');
    await advance(450);

    expect(reconnecting()).toHaveTextContent('Reconnecting…');
    expect(events.connections).toHaveLength(2);
  });

  it('waits as long as an unavailable server asks', async () => {
    events = workItemEvents([
      () => problemResponse(503, 'service_unavailable', { 'Retry-After': '7' }),
    ]);
    server.use(events.handler);
    lists({ items: [workItem(1)] });
    renderApp('/admin/work-items');
    await screen.findByRole('list', { name: 'Running and up next' });
    await opened(1);

    await advance(6999);
    expect(events.connections).toHaveLength(1);
    await advance(1);
    await opened(2);
  });

  it('renews an expired access token and carries on', async () => {
    let refreshes = 0;
    server.use(
      refreshRespondsWith(() =>
        HttpResponse.json({ ...adminSession, accessToken: `token-${String(++refreshes)}` }),
      ),
    );
    events = workItemEvents([() => HttpResponse.json({ status: 401 }, { status: 401 })]);
    server.use(events.handler);
    await openList({ items: [workItem(1)] });
    await advance(50);
    await opened(2);

    expect(events.connections.map(({ bearer }) => bearer)).toEqual([
      'Bearer token-1',
      'Bearer token-2',
    ]);
    expect(reconnecting()).toBeEmptyDOMElement();
  });

  it.each([403, 404])('stops on a %i and shows the screen as not found', async (status) => {
    events = workItemEvents([() => problemResponse(status, 'gone')]);
    server.use(events.handler);
    lists({ items: [workItem(1)] });
    renderApp('/admin/work-items');

    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeVisible();
    expect(screen.queryByRole('list', { name: 'Running and up next' })).toBeNull();
    await advance(60_000);
    expect(events.connections).toHaveLength(1);
  });

  it('closes while the tab is hidden, and resumes from its last event when it shows again', async () => {
    const { stream } = await openList({ items: [workItem(1)], streamFrom: listCursor });
    await on(stream, '2026-11-12T12:07:00Z', workItem(1, { updatedAt: '2026-11-12T12:07:00Z' }));

    act(() => {
      becomes('hidden');
    });
    await advance(0);
    expect(reconnecting()).toBeEmptyDOMElement();
    await on(stream, 'b', workItem(1, { status: 'Running', updatedAt: '2026-11-12T12:08:00Z' }));
    await advance(60_000);

    expect(within(rowOf('Crawl')).getByRole('img', { name: 'Queued' })).toBeVisible();
    expect(events.connections).toHaveLength(1);
    act(() => {
      becomes('visible');
    });
    await opened(2);
    expect(lastEventIds()).toEqual([listCursor, '2026-11-12T12:07:00Z']);
  });

  it('closes when the admin leaves, and starts from a fresh list on the way back', async () => {
    let cursor = 0;
    lists((_, group) =>
      group === 'Active'
        ? { items: [workItem(1)], streamFrom: `2026-11-12T12:0${String(++cursor)}:00Z` }
        : { streamFrom: '2026-11-12T12:59:00Z' },
    );
    const { router } = renderApp('/admin/work-items');
    await screen.findByRole('list', { name: 'Running and up next' });
    const stream = await opened(1);

    await act(() => router.navigate({ to: '/settings' }));
    await advance(60_000);
    expect(events.connections).toHaveLength(1);
    await act(() => router.navigate({ to: '/admin/work-items' }));
    await screen.findByRole('list', { name: 'Running and up next' });
    const again = await opened(2);

    expect(lastEventIds()).toEqual(['2026-11-12T12:01:00Z', '2026-11-12T12:02:00Z']);
    expect(afters()).toEqual([null, null]);
    await on(stream, 'a', workItem(7, { kind: 'ProxySweep' }));
    await on(again, 'b', workItem(6, { kind: 'TokenCleanup' }));
    expect(await screen.findByRole('button', { name: 'Token cleanup' })).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Proxy sweep' })).toBeNull();
  });

  it.each([
    ['Finished', '2026-11-12T12:02:00Z', '2026-11-12T12:02:00.5Z', '2026-11-12T12:02:00Z'],
    ['Active', '2026-11-12T12:02:00.000001Z', '2026-11-12T12:02:00Z', '2026-11-12T12:02:00Z'],
    ['either', '2026-11-12T12:02:00Z', '2026-11-12T12:02:00Z', '2026-11-12T12:02:00Z'],
  ])(
    'follows the stream from the earlier first page, here %s',
    async (_, finishedFrom, activeFrom, expected) => {
      lists((__, group) => ({ streamFrom: group === 'Active' ? activeFrom : finishedFrom }));
      renderApp('/admin/work-items');
      await opened(1);

      expect(lastEventIds()).toEqual([expected]);
    },
  );

  it('waits for both first pages before it follows the stream', async () => {
    const page = hold();
    lists(async (_, group) => {
      if (group === 'Finished') await page.until;
      return {};
    });
    renderApp('/admin/work-items');
    await within(await screen.findByRole('region', { name: 'Running and up next' })).findByText(
      'Nothing here yet.',
    );
    await advance(1000);
    expect(events.connections).toHaveLength(0);

    page.release();

    await opened(1);
  });

  it('forgets what the stream added when the admin leaves', async () => {
    lists({ items: [workItem(1)] });
    const { router } = renderApp('/admin/work-items');
    await screen.findByRole('list', { name: 'Running and up next' });
    await on(await opened(1), 'a', workItem(7, { kind: 'ProxySweep' }));
    await screen.findByRole('button', { name: 'Proxy sweep' });

    await act(() => router.navigate({ to: '/settings' }));
    await act(() => router.navigate({ to: '/admin/work-items' }));
    await screen.findByRole('list', { name: 'Running and up next' });
    await opened(2);

    expect(kinds()).toEqual(['Crawl']);
  });

  it('forgets only the work queue when the admin leaves', async () => {
    const asked = new Set<string>();
    server.use(
      onThisDayAnswers(async (date) => {
        if (asked.has(date)) await delay(5000);
        asked.add(date);
        return HttpResponse.json({
          date,
          years: [yearGroup(2023, memory(assetIdOf('mira'), 2023))],
        });
      }),
    );
    lists({ items: [workItem(1)] });
    const { router } = renderApp('/');
    expect(await screen.findByRole('link', memoriesOf('mira'))).toBeVisible();

    await act(() => router.navigate({ to: '/admin/work-items' }));
    await screen.findByRole('list', { name: 'Running and up next' });
    await act(() => router.navigate({ to: '/' }));

    expect(screen.getByRole('link', memoriesOf('mira'))).toBeVisible();
  });

  it('closes when the admin is signed out in another tab', async () => {
    const tabs = sharedTabs();
    lists({ items: [workItem(1)] });
    renderApp('/admin/work-items', { tabs: tabs.tab() });
    await screen.findByRole('list', { name: 'Running and up next' });
    await opened(1);

    act(() => {
      tabs.tab().announce('signed-out');
    });

    expect(
      await screen.findByRole('heading', { name: 'Sign in to access your memories' }),
    ).toBeVisible();
    await advance(60_000);
    expect(events.connections).toHaveLength(1);
  });

  it('starts again, listing afresh, when another tab signs in', async () => {
    const tabs = sharedTabs();
    lists({ items: [workItem(1)] });
    renderApp('/admin/work-items', { tabs: tabs.tab() });
    await screen.findByRole('list', { name: 'Running and up next' });
    const stream = await opened(1);

    act(() => {
      tabs.tab().announce('signed-in');
    });
    await advance(1000);
    expect(afters()).toEqual([null, null]);
    await screen.findByRole('list', { name: 'Running and up next' });
    const again = await opened(2);
    await on(stream, 'a', workItem(7, { kind: 'ProxySweep' }));
    await on(again, 'b', workItem(6, { kind: 'TokenCleanup' }));

    expect(await screen.findByRole('button', { name: 'Token cleanup' })).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Proxy sweep' })).toBeNull();
  });
});

describe('a card', () => {
  it('opens in place on a click anywhere, and closes with its button at the bottom', async () => {
    const { container } = await openList({
      items: [workItem(2, { kind: 'ProxySweep' }), workItem(1)],
    });
    expect(isOpen('Crawl')).toBe(false);
    expect(within(rowOf('Crawl')).queryByRole('list')).toBeNull();

    fireEvent.click(within(rowOf('Crawl')).getByText(/^Nov 12, /));

    expect(isOpen('Crawl')).toBe(true);
    expect(isOpen('Proxy sweep')).toBe(false);
    expect(within(rowOf('Crawl')).getByRole('list')).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
    fireEvent.click(closeIn('Crawl'));
    expect(isOpen('Crawl')).toBe(false);
    expect(within(rowOf('Crawl')).queryByRole('list')).toBeNull();
  });

  it('opens and closes from the keyboard with its title', async () => {
    await openList({ items: [workItem(1)] });
    const keyboard = user();
    toggleOf(rowOf('Crawl')).focus();

    await keyboard.keyboard('{Enter}');
    expect(isOpen('Crawl')).toBe(true);
    await keyboard.keyboard(' ');
    expect(isOpen('Crawl')).toBe(false);
  });

  it('closes on a click on the open card, but not on its text', async () => {
    await openList({
      items: [
        workItem(1, { status: 'Failed', finishedAt: '2026-11-12T12:05:00Z', error: 'IOException' }),
      ],
    });
    fireEvent.click(rowOf('Crawl'));
    expect(isOpen('Crawl')).toBe(true);

    fireEvent.click(within(rowOf('Crawl')).getByText('Requested'));
    fireEvent.click(within(rowOf('Crawl')).getByText('IOException'));
    expect(isOpen('Crawl')).toBe(true);
    fireEvent.click(within(rowOf('Crawl')).getByRole('img', { name: 'Failed' }));
    expect(isOpen('Crawl')).toBe(false);
    fireEvent.click(rowOf('Crawl'));
    fireEvent.click(
      within(rowOf('Crawl')).getByRole('img', { name: 'Failed' }).firstElementChild as Element,
    );
    expect(isOpen('Crawl')).toBe(false);
    fireEvent.click(rowOf('Crawl'));
    fireEvent.click(rowOf('Crawl'));
    expect(isOpen('Crawl')).toBe(false);
  });

  it('neither opens nor closes while text is selected', async () => {
    await openList({ items: [workItem(1)] });
    const date = within(rowOf('Crawl')).getByText(/^Nov 12, /);
    const selection = document.getSelection() as Selection;
    selection.selectAllChildren(date);

    fireEvent.click(date);
    expect(isOpen('Crawl')).toBe(false);
    selection.removeAllRanges();
    fireEvent.click(date);
    expect(isOpen('Crawl')).toBe(true);
    selection.selectAllChildren(date);
    fireEvent.click(rowOf('Crawl'));
    expect(isOpen('Crawl')).toBe(true);
    selection.removeAllRanges();
  });

  it('is not toggled by Cancel', async () => {
    server.use(cancelAnswers(() => problemResponse(404, 'missing')));
    await openList({ items: [workItem(1)] });
    const cancel = () =>
      within(rowOf('Crawl')).getByRole('button', { name: /^Cancel Crawl, requested/ });

    fireEvent.click(cancel());
    await user().click(cancel());
    fireEvent.click(await within(rowOf('Crawl')).findByText("Couldn't cancel it. Try again."));
    expect(isOpen('Crawl')).toBe(false);
    fireEvent.click(rowOf('Crawl'));
    fireEvent.click(cancel());
    await user().click(cancel());
    expect(isOpen('Crawl')).toBe(true);
  });

  it('stays open, and in place, through live updates and newer requests', async () => {
    const { stream } = await openList({
      items: [
        workItem(1, { kind: 'ProxySweep' }),
        workItem(2, { kind: 'TokenCleanup' }),
        workItem(3),
      ],
    });
    fireEvent.click(rowOf('Crawl'));
    fireEvent.click(rowOf('Proxy sweep'));

    await on(stream, 'a', workItem(3, { status: 'Running', updatedAt: '2026-11-12T12:10:00Z' }));
    await on(stream, 'b', workItem(5, { kind: 'BurstDetection' }));

    expect(await within(rowOf('Crawl')).findByRole('img', { name: 'Running' })).toBeVisible();
    expect(kinds()).toEqual(['Crawl', 'Proxy sweep', 'Token cleanup', 'Burst detection']);
    expect(rows().map((row) => toggleOf(row).getAttribute('aria-expanded'))).toEqual([
      'true',
      'true',
      'false',
      'false',
    ]);
  });
});

describe('the timeline', () => {
  const open = async (item: WorkItem) => {
    const rendered = await openList({ items: [item] });
    fireEvent.click(toggleOf(rowOf('Crawl')));
    return rendered;
  };

  it('follows a running item from its request, with the Worker, attempt and stalls', async () => {
    const { container } = await open(
      workItem(1, {
        status: 'Running',
        requestedAt: local(11, 12, 21, 41),
        startedAt: local(11, 12, 21, 42),
        claimedBy: 'worker-mira',
        attempt: 2,
        stalls: 1,
        progress: { done: 40, total: 100 },
        result: { ...results.Crawl, duplicates: null },
        resultIsPartial: true,
      }),
    );

    expect(within(rowOf('Crawl')).getAllByText(/Nov 12/)).toEqual([
      within(rowOf('Crawl')).getByText('Nov 12, 9:41 PM'),
    ]);
    expect(steps('Crawl')).toEqual([
      ['Requested', '9:41 PM', 'Scheduled'],
      ['Started', '9:42 PM', 'worker-mira · Attempt 2 · Stalled 1×'],
      ['Finished'],
    ]);
    const pending = within(rowOf('Crawl')).getAllByRole('listitem').at(-1) as HTMLElement;
    expect(within(pending).getByRole('img', { name: 'Not yet' })).toBeVisible();
    expect(
      within(rowOf('Crawl'))
        .getAllByRole('img')
        .map((icon) => icon.getAttribute('aria-label')),
    ).toEqual(['Running', 'Not yet']);
    expect(within(rowOf('Crawl')).getByRole('heading', { name: 'Result so far' })).toBeVisible();
    expect(
      within(rowOf('Crawl')).getAllByText('Not counted: the crawl was cancelled'),
    ).toHaveLength(1);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('names only the Worker on a first attempt that never stalled', async () => {
    await open(
      workItem(1, {
        status: 'Running',
        requestedAt: local(11, 12, 9, 0),
        startedAt: local(11, 12, 9, 1),
        claimedBy: 'worker-mira',
        attempt: 1,
      }),
    );

    expect(steps('Crawl')[1]).toEqual(['Started', '9:01 AM', 'worker-mira']);
  });

  it('shows a queued item waiting to start, with the stalls it had', async () => {
    await open(workItem(1, { requestedAt: local(11, 12, 9, 0), stalls: 2 }));

    expect(steps('Crawl')).toEqual([
      ['Requested', '9:00 AM', 'Scheduled'],
      ['Started', 'Stalled 2×'],
    ]);
    expect(within(rowOf('Crawl')).getByRole('img', { name: 'Not yet' })).toBeVisible();
  });

  it('shows a queued item that never stalled waiting to start', async () => {
    await open(workItem(1, { requestedAt: local(11, 12, 9, 0) }));

    expect(steps('Crawl')).toEqual([['Requested', '9:00 AM', 'Scheduled'], ['Started']]);
  });

  it('ends a failed run with its error, dating the steps before the day it ended', async () => {
    const { container } = await open(
      workItem(1, {
        status: 'Failed',
        requestedAt: local(11, 11, 23, 50),
        startedAt: local(11, 11, 23, 55),
        cancelRequestedAt: local(11, 12, 0, 5),
        finishedAt: local(11, 12, 0, 10),
        claimedBy: 'worker-mira',
        progress: { done: 3, total: null },
        error: 'IOException: the share went away',
      }),
    );

    expect(within(rowOf('Crawl')).getByText('Nov 12, 12:10 AM')).toBeVisible();
    expect(steps('Crawl')).toEqual([
      ['Requested', 'Nov 11, 11:50 PM', 'Scheduled'],
      ['Started', 'Nov 11, 11:55 PM', 'worker-mira'],
      ['Cancel requested', '12:05 AM'],
      ['Failed', '12:10 AM', 'IOException: the share went away'],
    ]);
    expect(within(rowOf('Crawl')).queryByRole('img', { name: 'Not yet' })).toBeNull();
    expect(within(rowOf('Crawl')).queryByRole('heading', { level: 4 })).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('keeps the menu of a long press on the error, to copy it for a bug report', async () => {
    await open(
      workItem(1, { status: 'Failed', finishedAt: '2026-11-12T12:05:00Z', error: 'IOException' }),
    );

    expect(openMenu(within(rowOf('Crawl')).getByText('IOException'), 'touch')).toBe(true);
  });

  it('dates a run across the new year with the year only outside this one', async () => {
    await open(
      workItem(1, {
        status: 'Succeeded',
        requestedAt: local(12, 31, 23, 0, 2025),
        startedAt: local(1, 1, 0, 0),
        finishedAt: local(1, 1, 0, 30),
        attempt: 3,
        result: results.TokenCleanup,
      }),
    );

    expect(within(rowOf('Crawl')).getByText('Jan 1, 12:30 AM')).toBeVisible();
    expect(steps('Crawl')).toEqual([
      ['Requested', 'Dec 31, 2025, 11:00 PM', 'Scheduled'],
      ['Started', '12:00 AM', 'Attempt 3'],
      ['Succeeded', '12:30 AM'],
    ]);
    expect(within(rowOf('Crawl')).getByRole('heading', { name: 'Result' })).toBeVisible();
  });

  it('ends a run cancelled before it started, without its error', async () => {
    await open(
      workItem(1, {
        status: 'Cancelled',
        requestedAt: local(11, 12, 9, 0),
        finishedAt: local(11, 12, 9, 3),
        error: 'Superseded',
      }),
    );

    expect(steps('Crawl')).toEqual([
      ['Requested', '9:00 AM', 'Scheduled'],
      ['Cancelled', '9:03 AM'],
    ]);
  });
});

describe('who and whose', () => {
  it('names the admin who requested an item and the owner of its storage config', async () => {
    const { container } = await openList({
      items: [
        workItem(1, {
          requestedAt: local(11, 12, 9, 0),
          requestedByName: 'alice',
          ownerName: 'mira',
        }),
      ],
    });
    fireEvent.click(toggleOf(rowOf('Crawl')));

    expect(steps('Crawl')[0]).toEqual(['Requested', '9:00 AM', 'By alice']);
    expect(within(rowOf('Crawl')).getByText('For mira')).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('names no owner for work scoped to no storage config', async () => {
    await openList({ items: [workItem(1, { kind: 'ProxySweep', requestedByName: 'alice' })] });
    fireEvent.click(toggleOf(rowOf('Proxy sweep')));

    expect(within(rowOf('Proxy sweep')).queryByText(/^For\b/)).toBeNull();
  });
});

describe('the result', () => {
  const fieldsIn = (element: HTMLElement) =>
    within(element)
      .queryAllByRole('term')
      .map((term) => [term.textContent, term.nextElementSibling?.textContent]);

  const opened = async (item: WorkItem, label: string) => {
    const rendered = await openList({ items: [item] });
    fireEvent.click(toggleOf(rowOf(label)));
    return rendered;
  };

  const shown = async (item: WorkItem, label: string) => {
    const { container } = await opened(item, label);
    return { container, fields: fieldsIn(rowOf(label)) };
  };

  const cardOf = (title: string) =>
    within(rowOf('Crawl'))
      .getByRole('heading', { level: 5, name: title })
      .closest('section') as HTMLElement;

  const cards = () =>
    within(rowOf('Crawl'))
      .getAllByRole('heading', { level: 5 })
      .map((heading) => {
        const card = heading.closest('section') as HTMLElement;
        return {
          title: heading.textContent,
          fields: fieldsIn(card),
          notes: [...card.querySelectorAll('p')].map((p) => p.textContent),
        };
      });

  const crawled = (
    result: Partial<components['schemas']['WorkResultCrawlResult']>,
    partial = false,
  ) =>
    workItem(1, {
      status: partial ? 'Cancelled' : 'Succeeded',
      result: { ...results.Crawl, ...result },
      resultIsPartial: partial,
    });

  it.each([
    ['TokenCleanup', 'Token cleanup', [['Tokens deleted', '4']]],
    [
      'WorkItemRetention',
      'Work item retention',
      [
        ['Items deleted', '12'],
        ['Finished before', 'Nov 5, 2026, 12:00 PM'],
        ['Workers forgotten', '1'],
      ],
    ],
    [
      'BurstDetection',
      'Burst detection',
      [
        ['Photos checked', '40'],
        ['Bursts created', '2'],
        ['Bursts merged', '1'],
        ['Bursts dissolved', '3'],
      ],
    ],
    [
      'CompactPreview',
      'Compact previews',
      [
        ['Made', '9'],
        ['Failed', '1'],
        ['Remaining', '40'],
      ],
    ],
    [
      'ProxySweep',
      'Proxy sweep',
      [
        ['Orphaned files', '3'],
        ['Their size', '2,048 B'],
        ['Temporary files', '1'],
        ['Storage folders gone', '2'],
      ],
    ],
    [
      'ProxyDeletion',
      'Proxy deletion',
      [
        ['Deleted', '5'],
        ['Kept, in use', '1'],
        ['Kept, changed', '2'],
        ['Already gone', '3'],
        ['Failed', '4'],
      ],
    ],
    [
      'AssetPurge',
      'Purge',
      [
        ['Forgotten', '6'],
        ['Kept, restored', '1'],
        ['Already gone', '2'],
        ['Proxy files deleted', '12'],
        ['Proxy files kept', '3'],
        ['Proxy files not deleted', '4'],
      ],
    ],
  ] as const)('names every count of a %s result', async (kind, label, fields) => {
    const result = await shown(
      workItem(1, { kind, status: 'Succeeded', result: results[kind] }),
      label,
    );

    expect(result.fields).toEqual(fields);
    expect(within(rowOf(label)).queryAllByRole('heading', { level: 5 })).toEqual([]);
    expect(await axeResults(result.container)).toHaveNoViolations();
  });

  it.each([
    [
      'TokenCleanup',
      'Token cleanup',
      { kind: 'TokenCleanup', deleted: 0 },
      [['Tokens deleted', '0']],
    ],
    [
      'WorkItemRetention',
      'Work item retention',
      { ...results.WorkItemRetention, deleted: 0, workersForgotten: 0 },
      [
        ['Items deleted', '0'],
        ['Finished before', 'Nov 5, 2026, 12:00 PM'],
      ],
    ],
    [
      'BurstDetection',
      'Burst detection',
      {
        kind: 'BurstDetection',
        checked: 0,
        created: 0,
        merged: 0,
        dissolved: 0,
        matched: 0,
        notMatched: 0,
      },
      [['Photos checked', '0']],
    ],
    [
      'CompactPreview',
      'Compact previews',
      { kind: 'CompactPreview', converted: 0, failed: 0, remaining: 0, waitingForSpace: 0 },
      [['Made', '0']],
    ],
    [
      'ProxySweep',
      'Proxy sweep',
      { kind: 'ProxySweep', orphans: 0, bytes: 0, temporaryFiles: 0, configsGone: 0 },
      [['Orphaned files', '0']],
    ],
    [
      'ProxyDeletion',
      'Proxy deletion',
      {
        kind: 'ProxyDeletion',
        deleted: 0,
        skippedReferenced: 0,
        skippedChanged: 0,
        missing: 0,
        failed: 0,
      },
      [['Deleted', '0']],
    ],
    [
      'AssetPurge',
      'Purge',
      {
        kind: 'AssetPurge',
        purged: 0,
        skippedRestored: 0,
        alreadyGone: 0,
        proxyFilesDeleted: 0,
        proxyFilesKept: 0,
        proxyFilesFailed: 0,
      },
      [['Forgotten', '0']],
    ],
  ] as const)(
    'hides the zero counts of a %s result, but not its main count',
    async (kind, label, result, fields) => {
      const shownResult = await shown(workItem(1, { kind, status: 'Succeeded', result }), label);

      expect(shownResult.fields).toEqual(fields);
    },
  );

  it('keeps every other count that is not zero', async () => {
    const result = await shown(
      workItem(1, {
        kind: 'ProxySweep',
        status: 'Succeeded',
        result: { kind: 'ProxySweep', orphans: 0, bytes: 1, temporaryFiles: 0, configsGone: 1 },
      }),
      'Proxy sweep',
    );

    expect(result.fields).toEqual([
      ['Orphaned files', '0'],
      ['Their size', '1 B'],
      ['Storage folders gone', '1'],
    ]);
  });

  it('shows how many compact previews wait for space', async () => {
    const result = await shown(
      workItem(1, {
        kind: 'CompactPreview',
        status: 'Succeeded',
        result: {
          kind: 'CompactPreview',
          converted: 3,
          failed: 0,
          remaining: 0,
          waitingForSpace: 7,
        },
      }),
      'Compact previews',
    );

    expect(result.fields).toEqual([
      ['Made', '3'],
      ['Waiting for space', '7'],
    ]);
  });

  it('explains burst detection’s pair counts behind an ⓘ, by tap, and keeps the card open', async () => {
    const { container } = await opened(
      workItem(1, { kind: 'BurstDetection', status: 'Succeeded', result: results.BurstDetection }),
      'Burst detection',
    );

    const row = rowOf('Burst detection');
    await user().click(within(row).getByRole('button', { name: 'About this result' }));

    expect(screen.getByRole('dialog', { name: 'About this result' })).toHaveTextContent(
      'Of the neighbouring pairs compared, 9 matched and 11 did not.',
    );
    expect(within(row).getByRole('heading', { name: 'Result', hidden: true })).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('opens an ⓘ from the keyboard, and Escape puts focus back on it', async () => {
    await opened(
      workItem(1, { kind: 'BurstDetection', status: 'Succeeded', result: results.BurstDetection }),
      'Burst detection',
    );
    const info = within(rowOf('Burst detection')).getByRole('button', {
      name: 'About this result',
    });
    const keyboard = user();

    act(() => {
      info.focus();
    });
    await keyboard.keyboard('{Enter}');
    expect(screen.getByRole('dialog', { name: 'About this result' })).toBeVisible();
    await keyboard.keyboard('{Escape}');
    await advance(50);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(info).toHaveFocus();
    expect(within(rowOf('Burst detection')).getByRole('heading', { name: 'Result' })).toBeVisible();
  });

  it('gives no ⓘ to a kind with nothing to explain', async () => {
    await opened(
      workItem(1, { kind: 'TokenCleanup', status: 'Succeeded', result: results.TokenCleanup }),
      'Token cleanup',
    );

    expect(within(rowOf('Token cleanup')).queryByRole('button', { name: /^About/ })).toBeNull();
  });

  it('shows a crawl as four cards', async () => {
    const { container } = await opened(crawled({}), 'Crawl');

    expect(cards()).toEqual([
      { title: 'Checked', fields: [['New or changed', '300']], notes: ['1,190 of 1,200'] },
      {
        title: 'Not read',
        fields: [
          ['Failed', '10'],
          ['Unsupported', '2'],
          ['Links', '1'],
          ['Waiting to retry', '3'],
          ['Waiting for space', '0'],
        ],
        notes: [],
      },
      {
        title: 'Duplicates',
        fields: [
          ['In this storage folder', '5'],
          ['Also in another storage folder', '6'],
        ],
        notes: [],
      },
      {
        title: 'Missing files',
        fields: [
          ['Now missing', '7'],
          ['Found again', '8'],
        ],
        notes: ["Missing files weren't looked for: The storage folder looked empty"],
      },
    ]);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('keeps unsupported and failed files apart, and shows a crawl’s zeros', async () => {
    await opened(
      crawled({
        failed: 4,
        skippedUnsupported: 4,
        skippedLinks: 0,
        skippedFailing: 0,
        reconciliation: { softDeleted: 0, autoRestored: 0, skippedBecause: null },
      }),
      'Crawl',
    );

    expect(fieldsIn(cardOf('Not read'))).toEqual([
      ['Failed', '4'],
      ['Unsupported', '4'],
      ['Links', '0'],
      ['Waiting to retry', '0'],
      ['Waiting for space', '0'],
    ]);
    expect(cards().at(-1)).toEqual({
      title: 'Missing files',
      fields: [
        ['Now missing', '0'],
        ['Found again', '0'],
      ],
      notes: [],
    });
  });

  it('warns that files wait for space on the proxy disk', async () => {
    const { container } = await opened(crawled({ waitingForSpace: 4 }), 'Crawl');

    expect(cards()[1]).toEqual({
      title: 'Not read',
      fields: [
        ['Failed', '10'],
        ['Unsupported', '2'],
        ['Links', '1'],
        ['Waiting to retry', '3'],
        ['Waiting for space', '4'],
      ],
      notes: [
        "4 new or changed files wait for the next crawl: their smaller copies don't fit on the proxy disk.",
      ],
    });
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('says that one file waits for space', async () => {
    await opened(crawled({ waitingForSpace: 1 }), 'Crawl');

    expect(cardOf('Not read')).toHaveTextContent(
      "1 new or changed file waits for the next crawl: its smaller copies don't fit on the proxy disk.",
    );
  });

  it('says why missing files were not looked for after an incomplete walk', async () => {
    await opened(
      crawled({
        reconciliation: { softDeleted: 0, autoRestored: 0, skippedBecause: 'IncompleteWalk' },
      }),
      'Crawl',
    );

    expect(cardOf('Missing files')).toHaveTextContent(
      "Missing files weren't looked for: A folder couldn't be read",
    );
  });

  it('says a cancelled crawl did not count its duplicates and missing files', async () => {
    await opened(crawled({ duplicates: null, reconciliation: null }, true), 'Crawl');

    expect(cards().slice(2)).toEqual([
      { title: 'Duplicates', fields: [], notes: ['Not counted: the crawl was cancelled'] },
      { title: 'Missing files', fields: [], notes: ['Not counted: the crawl was cancelled'] },
    ]);
    expect(within(rowOf('Crawl')).getByRole('heading', { name: 'Result so far' })).toBeVisible();
  });

  it('says when a finished crawl could not count its duplicates or missing files', async () => {
    await opened(crawled({ duplicates: null, reconciliation: null }), 'Crawl');

    expect(cards().slice(2)).toEqual([
      { title: 'Duplicates', fields: [], notes: ["Couldn't be counted"] },
      { title: 'Missing files', fields: [], notes: ["Couldn't be counted"] },
    ]);
  });

  it('gives each crawl card an ⓘ that explains it, and keeps the card open', async () => {
    const { container } = await opened(crawled({}), 'Crawl');

    expect(
      within(rowOf('Crawl'))
        .getAllByRole('button', { name: /^About/ })
        .map((button) => button.getAttribute('aria-label')),
    ).toEqual(['About Checked', 'About Not read', 'About Duplicates', 'About Missing files']);
    const row = rowOf('Crawl');
    await user().click(within(cardOf('Not read')).getByRole('button', { name: 'About Not read' }));

    expect(screen.getByRole('dialog', { name: 'About Not read' })).toHaveTextContent(
      "Failed files couldn't be read this time. Skipped files are not failures: unsupported files aren't photos or videos, links aren't followed, and a file that failed before waits a while before it's tried again.",
    );
    expect(within(row).getAllByRole('heading', { level: 5, hidden: true })).toHaveLength(4);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('shows no result section for an item that recorded none', async () => {
    await shown(workItem(1, { status: 'Succeeded' }), 'Crawl');

    expect(within(rowOf('Crawl')).queryByRole('heading', { level: 4 })).toBeNull();
  });
});

describe('the summary', () => {
  const finished = (kind: WorkItem['kind'], result: NonNullable<WorkItem['result']>) =>
    workItem(1, { kind, status: 'Succeeded', finishedAt: '2026-11-12T12:10:00Z', result });

  it.each([
    [
      'Crawl',
      'Crawl',
      { ...results.Crawl, found: 3312, processed: 3308, failed: 4 },
      '3,308 of 3,312 checked · 4 failed',
    ],
    ['Crawl', 'Crawl', { ...results.Crawl, found: 1, processed: 1, failed: 0 }, '1 of 1 checked'],
    [
      'Crawl',
      'Crawl',
      { ...results.Crawl, found: 9, processed: 4, failed: 2, waitingForSpace: 3 },
      '4 of 9 checked · 2 failed · 3 waiting for space',
    ],
    [
      'BurstDetection',
      'Burst detection',
      { ...results.BurstDetection, checked: 15, created: 2 },
      '15 photos checked · 2 bursts made',
    ],
    [
      'BurstDetection',
      'Burst detection',
      { ...results.BurstDetection, checked: 1, created: 1 },
      '1 photo checked · 1 burst made',
    ],
    [
      'BurstDetection',
      'Burst detection',
      { ...results.BurstDetection, checked: 0, created: 0 },
      '0 photos checked',
    ],
    [
      'CompactPreview',
      'Compact previews',
      { kind: 'CompactPreview', converted: 200, failed: 1, remaining: 2907, waitingForSpace: 0 },
      '200 made · 2,907 left · 1 failed',
    ],
    [
      'CompactPreview',
      'Compact previews',
      { kind: 'CompactPreview', converted: 2, failed: 1, remaining: 0, waitingForSpace: 1200 },
      '2 made · 1 failed · 1,200 waiting for space',
    ],
    [
      'CompactPreview',
      'Compact previews',
      { kind: 'CompactPreview', converted: 0, failed: 0, remaining: 0, waitingForSpace: 0 },
      '0 made',
    ],
    ['AssetPurge', 'Purge', { ...results.AssetPurge, purged: 12 }, '12 forgotten'],
    ['TokenCleanup', 'Token cleanup', { kind: 'TokenCleanup', deleted: 4 }, '4 tokens deleted'],
    ['TokenCleanup', 'Token cleanup', { kind: 'TokenCleanup', deleted: 1 }, '1 token deleted'],
    [
      'WorkItemRetention',
      'Work item retention',
      { ...results.WorkItemRetention, deleted: 12, workersForgotten: 1 },
      '12 items deleted · 1 Worker forgotten',
    ],
    [
      'WorkItemRetention',
      'Work item retention',
      { ...results.WorkItemRetention, deleted: 1, workersForgotten: 2 },
      '1 item deleted · 2 Workers forgotten',
    ],
    [
      'WorkItemRetention',
      'Work item retention',
      { ...results.WorkItemRetention, deleted: 0, workersForgotten: 0 },
      '0 items deleted',
    ],
    [
      'ProxySweep',
      'Proxy sweep',
      { ...results.ProxySweep, orphans: 3, temporaryFiles: 1 },
      '3 orphaned files · 1 temporary file',
    ],
    [
      'ProxySweep',
      'Proxy sweep',
      { ...results.ProxySweep, orphans: 1, temporaryFiles: 2 },
      '1 orphaned file · 2 temporary files',
    ],
    [
      'ProxySweep',
      'Proxy sweep',
      { ...results.ProxySweep, orphans: 0, temporaryFiles: 0 },
      '0 orphaned files',
    ],
    [
      'ProxyDeletion',
      'Proxy deletion',
      { ...results.ProxyDeletion, deleted: 5, failed: 4 },
      '5 deleted · 4 failed',
    ],
    [
      'ProxyDeletion',
      'Proxy deletion',
      { ...results.ProxyDeletion, deleted: 5, failed: 0 },
      '5 deleted',
    ],
  ] as const)('sums up a %s result, case %#', async (kind, label, result, summary) => {
    const { container } = await openList({ items: [finished(kind, result)] });

    expect(within(rowOf(label)).getByText(summary)).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('sums up what a failed or cancelled run did before it ended', async () => {
    await openList({
      items: [
        workItem(2, {
          kind: 'CompactPreview',
          status: 'Cancelled',
          finishedAt: '2026-11-12T12:10:00Z',
          result: {
            kind: 'CompactPreview',
            converted: 50,
            failed: 0,
            remaining: 10,
            waitingForSpace: 0,
          },
          resultIsPartial: true,
        }),
        workItem(1, {
          status: 'Failed',
          finishedAt: '2026-11-12T12:09:00Z',
          result: { ...results.Crawl, found: 10, processed: 4, failed: 0 },
          resultIsPartial: true,
        }),
      ],
    });

    expect(within(rowOf('Compact previews')).getByText('50 made · 10 left')).toBeVisible();
    expect(within(rowOf('Crawl')).getByText('4 of 10 checked')).toBeVisible();
  });

  it('shows the progress of a running item instead', async () => {
    await openList({
      items: [
        workItem(1, {
          status: 'Running',
          progress: { done: 12, total: 40 },
          result: { ...results.Crawl, found: 40, processed: 12, failed: 0 },
          resultIsPartial: true,
        }),
      ],
    });

    expect(within(rowOf('Crawl')).getByText('12 of 40')).toBeVisible();
    expect(within(rowOf('Crawl')).queryByText('12 of 40 checked')).toBeNull();
  });

  it('gives way to the full result while the card is open, and comes back when it closes', async () => {
    await openList({ items: [finished('TokenCleanup', results.TokenCleanup)] });

    fireEvent.click(toggleOf(rowOf('Token cleanup')));
    expect(within(rowOf('Token cleanup')).queryByText('4 tokens deleted')).toBeNull();
    fireEvent.click(closeIn('Token cleanup'));

    expect(within(rowOf('Token cleanup')).getByText('4 tokens deleted')).toBeVisible();
  });
});

describe('cancelling', () => {
  const cancelIn = (kind: string) =>
    within(rowOf(kind)).getByRole('button', { name: new RegExp(`^Cancel ${kind}, requested`) });

  it('is offered on queued and running items only', async () => {
    await openList({
      items: [
        workItem(5, { kind: 'ProxySweep', status: 'Queued' }),
        workItem(4, { kind: 'Crawl', status: 'Running' }),
        workItem(3, { kind: 'TokenCleanup', status: 'Succeeded' }),
        workItem(2, { kind: 'BurstDetection', status: 'Failed' }),
        workItem(1, { kind: 'ProxyDeletion', status: 'Cancelled' }),
      ],
    });

    expect(
      rows().map((row) => within(row).queryAllByRole('button', { name: /^Cancel / }).length),
    ).toEqual([1, 1, 0, 0, 0]);
  });

  it('shows a running item as cancelling until the stream reports it cancelled', async () => {
    const item = workItem(1, { status: 'Running' });
    server.use(
      cancelAnswers(() =>
        HttpResponse.json(
          { ...item, cancelRequestedAt: '2026-11-12T12:10:00Z', updatedAt: '2026-11-12T12:10:00Z' },
          { status: 202 },
        ),
      ),
    );
    const { stream, container } = await openList({ items: [item] });

    fireEvent.click(cancelIn('Crawl'));

    expect(await within(rowOf('Crawl')).findByRole('img', { name: 'Cancelling' })).toBeVisible();
    expect(within(rowOf('Crawl')).queryByRole('button', { name: /^Cancel / })).toBeNull();
    await on(stream, 'a', workItem(1, { status: 'Cancelled', updatedAt: '2026-11-12T12:11:00Z' }));
    expect(await within(region('Finished')).findByRole('img', { name: 'Cancelled' })).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('cancels a queued item at once', async () => {
    const item = workItem(1);
    server.use(
      cancelAnswers((id) =>
        id === item.id
          ? HttpResponse.json({
              ...item,
              status: 'Cancelled',
              updatedAt: '2026-11-12T12:10:00Z',
              finishedAt: '2026-11-12T12:10:00Z',
            })
          : problemResponse(404, 'missing'),
      ),
    );
    await openList({ items: [item] });

    fireEvent.click(cancelIn('Crawl'));

    expect(await within(region('Finished')).findByRole('img', { name: 'Cancelled' })).toBeVisible();
    expect(within(region('Running and up next')).getByText('Nothing here yet.')).toBeVisible();
  });

  it('shows how an item that finished meanwhile ended', async () => {
    const item = workItem(1, { status: 'Running' });
    server.use(
      cancelAnswers(() =>
        HttpResponse.json(
          {
            ...item,
            status: 'Succeeded',
            updatedAt: '2026-11-12T12:10:00Z',
            finishedAt: '2026-11-12T12:10:00Z',
          },
          { status: 409 },
        ),
      ),
    );
    await openList({ items: [item] });

    fireEvent.click(cancelIn('Crawl'));

    expect(await within(region('Finished')).findByRole('img', { name: 'Succeeded' })).toBeVisible();
  });

  it('says so when it fails', async () => {
    server.use(cancelAnswers(() => problemResponse(404, 'missing')));
    await openList({ items: [workItem(1)] });

    fireEvent.click(cancelIn('Crawl'));

    expect(await screen.findByRole('alert')).toHaveTextContent("Couldn't cancel it. Try again.");
  });

  it('says the server is temporarily unavailable when it answers 503', async () => {
    server.use(cancelAnswers(() => problemResponse(503, 'service_unavailable')));
    const { container } = await openList({ items: [workItem(1)] });

    fireEvent.click(cancelIn('Crawl'));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Anichron is temporarily unavailable. Try again shortly.',
    );
    expect(await axeResults(container)).toHaveNoViolations();
  });
});

describe('who sees the work queue', () => {
  it('a non-admin sees not found', async () => {
    server.use(refreshSucceeds(miraSession));
    lists({ items: [workItem(1)] });
    renderApp('/admin/work-items');

    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeVisible();
    expect(screen.queryByRole('link', { name: 'Today' })).toBeNull();
    expect(listed).toEqual([]);
  });

  it('an admin reaches it from the admin area', async () => {
    lists({ items: [workItem(1)] });
    renderApp('/admin');

    fireEvent.click(await screen.findByRole('link', { name: /^Work queue/ }));

    expect(await screen.findByRole('heading', { level: 1, name: 'Work queue' })).toBeVisible();
    expect(await screen.findByRole('button', { name: 'Crawl' })).toBeVisible();
  });
});

describe('the back control of the work queue', () => {
  const admin = { level: 1, name: 'Admin' } as const;

  it('goes back in history when it was opened from the admin area', async () => {
    lists({ items: [] });
    const { router } = renderApp('/admin');
    fireEvent.click(await screen.findByRole('link', { name: /^Work queue/ }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Work queue' })).toBeVisible();

    fireEvent.click(screen.getByRole('button', { name: 'Back' }));

    expect(await screen.findByRole('heading', admin)).toBeVisible();
    expect(router.history.canGoBack()).toBe(false);
  });

  it('replaces itself with the admin area when it was opened directly', async () => {
    lists({ items: [] });
    const { router } = renderApp('/admin/work-items');
    expect(await screen.findByRole('heading', { level: 1, name: 'Work queue' })).toBeVisible();

    fireEvent.click(screen.getByRole('button', { name: 'Back' }));

    expect(await screen.findByRole('heading', admin)).toBeVisible();
    expect(router.history.length).toBe(1);
    expect(router.history.canGoBack()).toBe(false);
  });

  it('goes back in history to the admin area that replaced it', async () => {
    lists({ items: [] });
    const { router } = renderApp('/admin/work-items');
    fireEvent.click(await screen.findByRole('button', { name: 'Back' }));
    fireEvent.click(await screen.findByRole('link', { name: /^Work queue/ }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Work queue' })).toBeVisible();

    fireEvent.click(screen.getByRole('button', { name: 'Back' }));

    expect(await screen.findByRole('heading', admin)).toBeVisible();
    expect(router.history.canGoBack()).toBe(false);
  });
});

describe('a link to one work item', () => {
  it('opens that card, with its section expanded', async () => {
    const linked = finished(2, { kind: 'Crawl' });
    const items = [
      finished(1, { kind: 'BurstDetection' }),
      finished(3, { kind: 'TokenCleanup' }),
      finished(4, { kind: 'CompactPreview' }),
    ];
    server.use(
      workItemAnswers((id) => (id === linked.id ? linked : new Response(null, { status: 404 }))),
    );
    lists({ items });
    const { container } = renderApp(`/admin/work-items?item=${linked.id}`);

    await screen.findByRole('list', { name: 'Finished' });
    await advance(0);

    expect(isOpen('Crawl')).toBe(true);
    expect(isOpen('Burst detection')).toBe(false);
    expect(screen.queryByText(/linked work item/)).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('says so when the item is gone, and opens nothing', async () => {
    server.use(workItemAnswers(() => problemResponse(404, 'not_found')));
    lists({ items: [finished(1, { kind: 'Crawl' })] });
    const { container } = renderApp(`/admin/work-items?item=${itemId(9)}`);

    expect(
      await screen.findByText('The linked work item has finished and been removed.'),
    ).toBeVisible();
    await waitFor(() => {
      expect(rowOf('Crawl')).toBeDefined();
    });
    expect(isOpen('Crawl')).toBe(false);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('says it could not open the item when the server fails', async () => {
    server.use(workItemAnswers(() => problemResponse(500, 'failed')));
    lists({ items: [finished(1, { kind: 'Crawl' })] });
    const { container } = renderApp(`/admin/work-items?item=${itemId(9)}`);

    expect(await screen.findByText("Couldn't open the linked work item.")).toBeVisible();
    await waitFor(() => {
      expect(rowOf('Crawl')).toBeDefined();
    });
    expect(isOpen('Crawl')).toBe(false);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('says the server is temporarily unavailable when it answers 503', async () => {
    server.use(workItemAnswers(() => problemResponse(503, 'service_unavailable')));
    lists({ items: [finished(1, { kind: 'Crawl' })] });
    const { container } = renderApp(`/admin/work-items?item=${itemId(9)}`);

    expect(
      await screen.findByText('Anichron is temporarily unavailable. Try again shortly.'),
    ).toBeVisible();
    expect(screen.queryByText(/linked work item/)).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('ignores an address item that is no id', async () => {
    const asked: string[] = [];
    server.use(
      workItemAnswers((id) => {
        asked.push(id);
        return problemResponse(400, 'invalid');
      }),
    );
    lists({ items: [finished(1, { kind: 'Crawl' })] });
    renderApp('/admin/work-items?item=abc');

    await screen.findByRole('list', { name: 'Finished' });
    await advance(0);

    expect(asked).toEqual([]);
    expect(screen.queryByText(/linked work item/)).toBeNull();
  });
});

describe('the queue work dialog', () => {
  const configId = '00000000-0000-0000-0001-000000000001';
  const config = storageConfig(configId, 'alice', '/data/originals/alice');
  const aliceOption = 'alice · /data/originals/alice';
  const other = storageConfig(
    '00000000-0000-0000-0001-000000000002',
    'mira',
    '/data/originals/mira',
  );

  async function openDialog(page: Page = { items: [] }, configs = [config]) {
    lists(page);
    server.use(storageConfigsAnswers(configs));
    const rendered = renderApp('/admin/work-items');
    await screen.findByRole('button', { name: 'Queue work' });
    await advance(0);
    fireEvent.click(screen.getByRole('button', { name: 'Queue work' }));
    await configsLoaded();
    return rendered;
  }

  const dialog = () => screen.getByRole('dialog', { name: 'Queue work' });
  const kindSelect = () => within(dialog()).getByRole('button', { name: /Kind$/ });
  const configSelect = () => within(dialog()).getByRole('button', { name: /Storage config$/ });
  const listbox = () => screen.getByRole('listbox');
  const configsLoaded = () => screen.findByRole('option', { name: aliceOption, hidden: true });
  const pick = async (select: HTMLElement, option: string) => {
    const u = user();
    await u.click(select);
    await u.click(await screen.findByRole('option', { name: option }));
  };

  it('offers the queueable kinds and the active configs by owner and root path', async () => {
    const { container } = await openDialog({ items: [] }, [config, other]);

    expect(kindSelect()).toHaveTextContent('Crawl');
    expect(configSelect()).toHaveTextContent('Select a storage config');
    expect(within(dialog()).getByRole('button', { name: 'Queue crawl' })).toBeDisabled();
    expect(await axeResults(container)).toHaveNoViolations();

    await user().click(kindSelect());
    expect(
      within(listbox())
        .getAllByRole('option')
        .map((o) => o.textContent),
    ).toEqual(['Crawl', 'Burst detection', 'Compact previews']);
    await user().keyboard('{Escape}');
    await user().click(configSelect());
    expect((await within(listbox()).findAllByRole('option')).map((o) => o.textContent)).toEqual([
      aliceOption,
      'mira · /data/originals/mira',
    ]);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it.each(motions)('closes on a pick and opens on the chosen kind, under %s', async (_, motion) => {
    motion();
    const { container } = await openDialog();

    await pick(kindSelect(), 'Burst detection');
    await advance(1000);

    expect(screen.queryByRole('listbox')).toBeNull();
    expect(kindSelect()).toHaveTextContent('Burst detection');
    await user().click(kindSelect());
    expect(within(listbox()).getByRole('option', { selected: true })).toHaveAccessibleName(
      'Burst detection',
    );
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('names the kind on the confirm button', async () => {
    await openDialog();

    await pick(kindSelect(), 'Burst detection');
    expect(within(dialog()).getByRole('button', { name: 'Queue burst detection' })).toBeVisible();
    await pick(kindSelect(), 'Compact previews');
    expect(within(dialog()).getByRole('button', { name: 'Queue compact previews' })).toBeVisible();
  });

  it('chooses from the keyboard', async () => {
    await openDialog();
    const u = user();
    act(() => {
      kindSelect().focus();
    });

    await u.keyboard('{Enter}');
    await advance(0);
    expect(within(listbox()).getByRole('option', { name: 'Crawl' })).toHaveFocus();
    await u.keyboard('{ArrowDown}{Enter}');
    await advance(50);

    expect(screen.queryByRole('listbox')).toBeNull();
    expect(kindSelect()).toHaveFocus();
    expect(kindSelect()).toHaveTextContent('Burst detection');
    expect(within(dialog()).getByRole('button', { name: 'Queue burst detection' })).toBeVisible();
  });

  it('closes on cancel and opens again with nothing chosen', async () => {
    await openDialog();
    await pick(kindSelect(), 'Burst detection');
    await pick(configSelect(), aliceOption);

    fireEvent.click(within(dialog()).getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('dialog')).toBeNull();

    fireEvent.click(screen.getByRole('button', { name: 'Queue work' }));
    await configsLoaded();
    expect(kindSelect()).toHaveTextContent('Crawl');
    expect(configSelect()).toHaveTextContent('Select a storage config');
  });

  it.each(motions)('is gone once cancelled under %s', async (_, motion) => {
    motion();
    const { container } = await openDialog();

    fireEvent.click(within(dialog()).getByRole('button', { name: 'Cancel' }));
    await advance(0);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(screen.getByRole('button', { name: 'Queue work' })).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('keeps what was chosen while it closes', async () => {
    const exits = holdExits();
    await openDialog();
    await pick(kindSelect(), 'Burst detection');
    await pick(configSelect(), aliceOption);

    fireEvent.click(within(dialog()).getByRole('button', { name: 'Cancel' }));
    await advance(0);

    expect(kindSelect()).toHaveTextContent('Burst detection');
    expect(configSelect()).toHaveTextContent(aliceOption);
    exits.finish();
    await advance(0);
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  describe('when no running Worker serves a config', () => {
    const unserved = storageConfig(
      '00000000-0000-0000-0001-000000000003',
      'mira',
      '/data/originals/mira',
      { served: false },
    );
    const warning =
      'No running Worker serves this storage config. The work stays queued until one starts.';

    it('warns once it is chosen, and still queues it (201)', async () => {
      const sent: unknown[] = [];
      server.use(
        queueWorkAnswers((body) => {
          sent.push(body);
          return HttpResponse.json(workItem(5, { storageConfigId: unserved.id }), {
            status: 201,
          });
        }),
      );
      const { container } = await openDialog({ items: [] }, [config, unserved]);
      expect(within(dialog()).queryByText(warning)).toBeNull();

      await pick(configSelect(), 'mira · /data/originals/mira');

      expect(within(dialog()).getByRole('status')).toHaveTextContent(warning);
      expect(await axeResults(container)).toHaveNoViolations();
      fireEvent.click(within(dialog()).getByRole('button', { name: 'Queue crawl' }));
      expect(await screen.findByRole('button', { name: 'Crawl' })).toBeVisible();
      expect(screen.queryByRole('dialog')).toBeNull();
      expect(sent).toEqual([{ kind: 'Crawl', storageConfigId: unserved.id }]);
    });

    it('does not warn for a config a running Worker serves', async () => {
      await openDialog({ items: [] }, [config, unserved]);
      await pick(configSelect(), 'mira · /data/originals/mira');

      await pick(configSelect(), aliceOption);

      expect(within(dialog()).queryByText(warning)).toBeNull();
    });
  });

  it('queues the chosen kind for the chosen config and shows the new card (201)', async () => {
    const sent: unknown[] = [];
    const created = workItem(5, { kind: 'BurstDetection', storageConfigId: configId });
    server.use(
      queueWorkAnswers((body) => {
        sent.push(body);
        return HttpResponse.json(created, { status: 201 });
      }),
    );
    await openDialog();

    await pick(kindSelect(), 'Burst detection');
    await pick(configSelect(), aliceOption);
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Queue burst detection' }));

    expect(await screen.findByRole('button', { name: 'Burst detection' })).toBeVisible();
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(sent).toEqual([{ kind: 'BurstDetection', storageConfigId: configId }]);
  });

  it('says the work is already queued and shows that card, opened and focused (200)', async () => {
    const existing = workItem(1, { storageConfigId: configId });
    server.use(queueWorkAnswers(() => HttpResponse.json(existing)));
    const { container } = await openDialog({ items: [existing] });

    await pick(configSelect(), aliceOption);
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Queue crawl' }));

    expect(await within(dialog()).findByText('This work is already queued.')).toHaveAttribute(
      'role',
      'status',
    );
    expect(within(dialog()).queryByRole('button', { name: 'Queue crawl' })).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();

    fireEvent.click(within(dialog()).getByRole('button', { name: 'Show it' }));
    await advance(0);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(kinds()).toEqual(['Crawl']);
    expect(isOpen('Crawl')).toBe(true);
    expect(toggleOf(rowOf('Crawl'))).toHaveFocus();
  });

  it('expands the section that holds a coalesced card, and opens it', async () => {
    const queued = workItem(3, { storageConfigId: configId });
    server.use(queueWorkAnswers(() => HttpResponse.json(queued)));
    await openDialog({
      items: [
        workItem(1, { kind: 'BurstDetection', status: 'Running' }),
        workItem(2, { kind: 'TokenCleanup' }),
        queued,
      ],
    });
    expect(screen.queryByRole('list', { name: 'Running and up next' })).toBeNull();

    await pick(configSelect(), aliceOption);
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Queue crawl' }));
    await within(dialog()).findByText('This work is already queued.');
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Show it' }));
    await advance(1000);

    expect(kindsIn('Running and up next')).toEqual(['Burst detection', 'Token cleanup', 'Crawl']);
    expect(isOpen('Crawl')).toBe(true);
    expect(toggleOf(rowOf('Crawl'))).toHaveFocus();
  });

  it('shows a coalesced card the list has not loaded yet', async () => {
    const later = workItem(5, { storageConfigId: configId });
    server.use(queueWorkAnswers(() => HttpResponse.json(later)));
    await openDialog({
      items: [workItem(3, { kind: 'BurstDetection' })],
      next: listCursor,
    });

    await pick(configSelect(), aliceOption);
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Queue crawl' }));
    await within(dialog()).findByText('This work is already queued.');

    fireEvent.click(within(dialog()).getByRole('button', { name: 'Show it' }));
    await advance(0);

    expect(kinds()).toEqual(['Burst detection', 'Crawl']);
    expect(toggleOf(rowOf('Crawl'))).toHaveFocus();
  });

  it.each([
    ['kind', () => kindSelect(), 'Burst detection', 'Queue burst detection'],
    ['config', () => configSelect(), 'mira · /data/originals/mira', 'Queue crawl'],
  ])(
    'asks for a new choice again when the %s changes after a coalesce',
    async (_, select, value, confirm) => {
      server.use(queueWorkAnswers(() => HttpResponse.json(workItem(1))));
      lists({ items: [] });
      server.use(storageConfigsAnswers([config, other]));
      renderApp('/admin/work-items');
      fireEvent.click(await screen.findByRole('button', { name: 'Queue work' }));
      await configsLoaded();
      await pick(configSelect(), aliceOption);
      fireEvent.click(within(dialog()).getByRole('button', { name: 'Queue crawl' }));
      await within(dialog()).findByText('This work is already queued.');

      await pick(select(), value);

      expect(within(dialog()).getByRole('status')).toBeEmptyDOMElement();
      expect(within(dialog()).getByRole('button', { name: confirm })).toBeEnabled();
    },
  );

  it('opens again without the last answer after a coalesce is cancelled', async () => {
    server.use(queueWorkAnswers(() => HttpResponse.json(workItem(1))));
    await openDialog();
    await pick(configSelect(), aliceOption);
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Queue crawl' }));
    await within(dialog()).findByText('This work is already queued.');

    fireEvent.click(within(dialog()).getByRole('button', { name: 'Cancel' }));
    fireEvent.click(screen.getByRole('button', { name: 'Queue work' }));
    await configsLoaded();

    expect(within(dialog()).getByRole('status')).toBeEmptyDOMElement();
    expect(within(dialog()).queryByRole('button', { name: 'Show it' })).toBeNull();
  });

  it('shows the same card again after it was closed', async () => {
    const existing = workItem(1, { storageConfigId: configId });
    server.use(queueWorkAnswers(() => HttpResponse.json(existing)));
    await openDialog({ items: [existing] });
    const showAgain = async () => {
      await pick(configSelect(), aliceOption);
      fireEvent.click(within(dialog()).getByRole('button', { name: 'Queue crawl' }));
      fireEvent.click(await within(dialog()).findByRole('button', { name: 'Show it' }));
      await advance(0);
    };
    await showAgain();
    fireEvent.click(toggleOf(rowOf('Crawl')));
    expect(isOpen('Crawl')).toBe(false);
    fireEvent.click(screen.getByRole('button', { name: 'Queue work' }));
    await configsLoaded();

    await showAgain();

    expect(isOpen('Crawl')).toBe(true);
    expect(toggleOf(rowOf('Crawl'))).toHaveFocus();
  });

  it('offers only the placeholder while the configs load, and stops loading them on leaving', async () => {
    const aborted: string[] = [];
    lists({ items: [] });
    server.use(
      http.get('/api/v1/admin/storage-configs', ({ request }) => {
        request.signal.addEventListener('abort', () => {
          aborted.push(request.url);
        });
        return new Promise<Response>(() => undefined);
      }),
    );
    const { router } = renderApp('/admin/work-items');
    fireEvent.click(await screen.findByRole('button', { name: 'Queue work' }));
    await advance(0);

    expect(configSelect()).toHaveTextContent('Select a storage config');
    await user().click(configSelect());
    expect(screen.queryByRole('option')).toBeNull();
    expect(within(dialog()).queryByText('There is no storage config yet.')).toBeNull();

    await act(() => router.navigate({ to: '/settings' }));
    await advance(0);

    expect(aborted).toHaveLength(1);
  });

  it('refreshes the configs when the chosen one is gone (404)', async () => {
    server.use(queueWorkAnswers(() => problemResponse(404, 'not_found')));
    await openDialog();
    server.use(storageConfigsAnswers([other]));

    await pick(configSelect(), aliceOption);
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Queue crawl' }));

    expect(
      await within(dialog()).findByText('That storage config is gone. Choose another.'),
    ).toHaveAttribute('role', 'status');
    expect(configSelect()).toHaveTextContent('Select a storage config');
    expect(within(dialog()).getByRole('button', { name: 'Queue crawl' })).toBeDisabled();
    await advance(0);
    await user().click(configSelect());
    expect((await within(listbox()).findAllByRole('option')).map((o) => o.textContent)).toEqual([
      'mira · /data/originals/mira',
    ]);
    expect(afters()).toEqual([null]);
  });

  it('keeps the chosen config and says queuing failed on a 403', async () => {
    server.use(queueWorkAnswers(() => problemResponse(403, 'forbidden')));
    await openDialog();

    await pick(configSelect(), aliceOption);
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Queue crawl' }));

    expect(await within(dialog()).findByRole('alert')).toHaveTextContent(
      "Couldn't queue it. Try again.",
    );
    expect(within(dialog()).queryByText('That storage config is gone. Choose another.')).toBeNull();
    expect(configSelect()).toHaveTextContent(aliceOption);
  });

  it('keeps the dialog open with an alert when queuing fails', async () => {
    server.use(queueWorkAnswers(() => problemResponse(500, 'unknown')));
    await openDialog();

    await pick(configSelect(), aliceOption);
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Queue crawl' }));

    expect(await within(dialog()).findByRole('alert')).toHaveTextContent(
      "Couldn't queue it. Try again.",
    );
    expect(within(dialog()).getByRole('button', { name: 'Queue crawl' })).toBeEnabled();
  });

  it.each([
    [429, 'rate_limited', 'Too many attempts from this device.'],
    [503, 'service_unavailable', 'Anichron is temporarily unavailable. Try again shortly.'],
  ])('says why queuing failed (%i %s)', async (status, code, message) => {
    server.use(queueWorkAnswers(() => problemResponse(status, code)));
    await openDialog();

    await pick(configSelect(), aliceOption);
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Queue crawl' }));

    expect(await within(dialog()).findByRole('alert')).toHaveTextContent(message);
  });

  it.each([
    [500, 'server_error', "Couldn't load the storage configs."],
    [503, 'service_unavailable', "Can't reach Anichron. Check your connection."],
  ])(
    'says the storage configs failed to load (%i %s), without a picker, and loads them on retry',
    async (status, code, message) => {
      let answers = 0;
      lists({ items: [] });
      server.use(
        http.get('/api/v1/admin/storage-configs', () =>
          ++answers <= 4 ? problemResponse(status, code) : HttpResponse.json([config]),
        ),
      );
      const { container } = renderApp('/admin/work-items');
      await screen.findByRole('button', { name: 'Queue work' });
      fireEvent.click(screen.getByRole('button', { name: 'Queue work' }));

      expect(await within(dialog()).findByText(message, {}, { timeout: 60_000 })).toBeVisible();
      expect(within(dialog()).queryByRole('button', { name: /Storage config$/ })).toBeNull();
      expect(within(dialog()).getByRole('button', { name: 'Queue crawl' })).toBeDisabled();
      expect(await axeResults(container)).toHaveNoViolations();

      fireEvent.click(within(dialog()).getByRole('button', { name: 'Try again' }));
      await configsLoaded();
      expect(within(dialog()).queryByText(message)).toBeNull();
      expect(configSelect()).toHaveTextContent('Select a storage config');
    },
  );

  it('keeps the loaded picker when a later read of the storage configs fails', async () => {
    let fails = false;
    lists({ items: [] });
    server.use(
      storageConfigsAnswers(() => (fails ? problemResponse(503, 'service_unavailable') : [config])),
    );
    const { router } = renderApp('/admin/work-items');
    await screen.findByRole('button', { name: 'Queue work' });
    await advance(0);
    fireEvent.click(screen.getByRole('button', { name: 'Queue work' }));
    await configsLoaded();
    fails = true;
    act(() => {
      void router.options.context.queryClient.invalidateQueries({
        queryKey: storageConfigsKey(),
      });
    });
    await advance(10_000);

    expect(configSelect()).toHaveTextContent('Select a storage config');
    expect(within(dialog()).queryByRole('button', { name: 'Try again' })).toBeNull();
  });

  it('leaves disabled configs out of the picker', async () => {
    const disabled = storageConfig(
      '00000000-0000-0000-0001-000000000009',
      'alice',
      '/data/originals/alice-old',
      {
        isDisabled: true,
      },
    );
    await openDialog({ items: [] }, [config, disabled, other]);

    await user().click(configSelect());
    expect((await within(listbox()).findAllByRole('option')).map((o) => o.textContent)).toEqual([
      aliceOption,
      'mira · /data/originals/mira',
    ]);
  });

  it('says there is no storage config yet when every config is disabled', async () => {
    lists({ items: [] });
    server.use(storageConfigsAnswers([{ ...config, isDisabled: true }]));
    renderApp('/admin/work-items');
    await screen.findByRole('button', { name: 'Queue work' });
    fireEvent.click(screen.getByRole('button', { name: 'Queue work' }));

    expect(await within(dialog()).findByText('There is no storage config yet.')).toBeVisible();
  });

  it('says there is no storage config yet when none is active', async () => {
    lists({ items: [] });
    server.use(storageConfigsAnswers([]));
    const { container } = renderApp('/admin/work-items');
    await screen.findByRole('button', { name: 'Queue work' });
    fireEvent.click(screen.getByRole('button', { name: 'Queue work' }));

    expect(await within(dialog()).findByText('There is no storage config yet.')).toBeVisible();
    expect(within(dialog()).getByRole('button', { name: 'Queue crawl' })).toBeDisabled();
    expect(await axeResults(container)).toHaveNoViolations();
  });
});
