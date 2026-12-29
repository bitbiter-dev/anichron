import { fireEvent, screen, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../../test/axe';
import { adminSession, problemResponse, refreshSucceeds } from '../../../test/handlers/auth';
import {
  countsOf,
  inGroups,
  worker,
  workersAnswers,
  workSchedulesAnswers,
  workItem,
  workItemAnswers,
  workItemCounts,
  workItemEvents,
  workItemPages,
} from '../../../test/handlers/work-items';
import { renderApp } from '../../../test/render-app';
import { server } from '../../../test/server';
import { advance } from '../../../test/time';

const local = (hour: number, minute: number, second = 0) =>
  new Date(2026, 10, 12, hour, minute, second).toISOString();

const section = () => screen.getByRole('region', { name: 'Workers' });
const heading = () => within(section()).getByRole('heading', { level: 2 });
const total = () => heading().parentElement?.lastElementChild?.textContent;
const rows = () => within(section()).getAllByRole('listitem');
const names = () => rows().map((row) => within(row).getAllByText(/@/)[0]?.textContent);
const rowOf = (name: string) => rows().find((row) => within(row).queryByText(name)) as HTMLElement;
const titleOf = (name: string) => within(rowOf(name)).getByText(name);
const fieldsOf = (name: string) =>
  within(rowOf(name))
    .getAllByRole('term')
    .map((term) => [term.textContent, term.nextElementSibling?.textContent]);
const stateOf = (name: string) =>
  ['Working', 'Idle', 'Offline'].find((state) => within(rowOf(name)).queryByText(state));
const linkOf = (name: string) => within(rowOf(name)).getByRole('button');

const foldIn = (name: string) =>
  within(screen.getByRole('region', { name })).getByRole('button', { name: /^Show (all|fewer)$/ });
const itemsIn = (name: string) => [...screen.getByRole('list', { name }).children];

const toggles = () =>
  within(screen.getByRole('main'))
    .getAllByRole('button')
    .filter((button) => button.hasAttribute('aria-expanded'))
    .filter((button) => !/^(Show (all|fewer))?$/.test(button.textContent));
const toggleOf = (kind: string) =>
  toggles().find((button) => button.textContent === kind) as HTMLElement;

const crawl = (id: string, ownerName: string | null = 'mira') => ({
  id,
  kind: 'Crawl' as const,
  ownerName,
});

async function openCollapsed() {
  const rendered = renderApp('/admin/work-items');
  await screen.findByRole('region', { name: 'Workers' });
  await advance(0);
  return rendered;
}

async function openPage() {
  const rendered = await openCollapsed();
  const fold = within(section()).queryByRole('button', { name: 'Show all' });
  if (fold) await press(fold);
  return rendered;
}

function lists(items: ReturnType<typeof workItem>[], next: string | null = null) {
  server.use(workItemPages(inGroups({ items, next })), workItemCounts(countsOf(items)));
}

async function press(button: HTMLElement) {
  fireEvent.click(button);
  for (let step = 0; step < 5; step++) await advance(0);
  await advance(1000);
}

beforeEach(() => {
  vi.setSystemTime(new Date(2026, 10, 12, 12, 30));
  server.use(
    refreshSucceeds(adminSession),
    workItemEvents().handler,
    workItemPages(() => ({ items: [] })),
    workItemCounts({ active: 0, finished: 0 }),
    workSchedulesAnswers([]),
  );
});

describe('the Workers section', () => {
  it('shows each Worker as Working, Idle or Offline, in that order, counted in the heading', async () => {
    server.use(
      workersAnswers([
        worker('a-old@worker', { running: false, servedUser: 'alice', lastSeenAt: local(7, 45) }),
        worker('b-idle@worker', { servedUser: 'mira' }),
        worker('c-busy@worker', { current: crawl('item-1') }),
        worker('d-idle@worker'),
      ]),
    );
    const { container } = await openPage();

    expect(heading()).toHaveTextContent('Workers');
    expect(total()).toBe('4 Workers');
    expect(names()).toEqual(['c-busy@worker', 'b-idle@worker', 'd-idle@worker', 'a-old@worker']);
    expect(names().map((name) => stateOf(name as string))).toEqual([
      'Working',
      'Idle',
      'Idle',
      'Offline',
    ]);
    expect(fieldsOf('c-busy@worker')).toEqual([
      ['Running', 'Crawl for mira'],
      ['Serves', 'All users'],
    ]);
    expect(fieldsOf('b-idle@worker')).toEqual([['Serves', 'mira']]);
    expect(fieldsOf('a-old@worker')).toEqual([
      ['Serves', 'alice'],
      ['Last seen', 'Nov 12, 7:45 AM'],
    ]);
    expect(within(rowOf('a-old@worker')).getByText('Nov 12, 7:45 AM')).toHaveAttribute(
      'dateTime',
      local(7, 45),
    );
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('warns above the Workers while the proxy disk is short of space, with the lowest free space', async () => {
    server.use(
      workersAnswers([
        worker('a@worker', { shortOfSpaceFreeBytes: 4_560_000_000 }),
        worker('b@worker', { shortOfSpaceFreeBytes: 3_000_000_000 }),
        worker('c@worker'),
        worker('d@worker'),
      ]),
    );
    const { container } = await openCollapsed();

    const warning = within(section()).getByText(
      "Proxy disk almost full: 3 GB free. New photos and videos wait until there's more space.",
    );
    expect(warning).toBeVisible();
    expect(warning).toHaveClass('text-danger');
    expect(
      warning.compareDocumentPosition(rows()[0] as HTMLElement) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it.each([
    [4_560_000_000, '4.6 GB free'],
    [4_949_999_999, '4.9 GB free'],
    [12_000_000_000, '12 GB free'],
    [0, '0 GB free'],
  ])('shows %d free bytes as %s', async (shortOfSpaceFreeBytes, shown) => {
    server.use(workersAnswers([worker('a@worker', { shortOfSpaceFreeBytes })]));
    await openCollapsed();

    expect(within(section()).getByText(/^Proxy disk almost full/)).toHaveTextContent(
      `Proxy disk almost full: ${shown}.`,
    );
  });

  it('says nothing about the proxy disk while there is enough space, and drops the warning once there is again', async () => {
    let workers = [
      worker('a@worker', { shortOfSpaceFreeBytes: 1_000_000_000 }),
      worker('b@worker'),
    ];
    server.use(workersAnswers(() => workers));
    await openCollapsed();
    expect(within(section()).getByText(/^Proxy disk almost full/)).toBeVisible();

    workers = [worker('a@worker'), worker('b@worker')];
    await advance(15_100);

    expect(screen.queryByText(/proxy disk/i)).toBeNull();
    expect(names()).toEqual(['a@worker', 'b@worker']);
  });

  it('pulses a Working title, or shows it in the accent colour under reduced motion', async () => {
    server.use(
      workersAnswers([worker('busy@worker', { current: crawl('item-1') }), worker('idle@worker')]),
    );
    await openPage();

    expect(titleOf('busy@worker')).toHaveClass(
      'motion-safe:animate-pulse',
      'motion-reduce:text-accent-on-backdrop',
    );
    expect(titleOf('idle@worker')).not.toHaveClass('motion-safe:animate-pulse');
    expect(titleOf('idle@worker')).not.toHaveClass('motion-reduce:text-accent-on-backdrop');
  });

  it('mutes an Offline Worker', async () => {
    server.use(
      workersAnswers([
        worker('busy@worker', { current: crawl('item-1') }),
        worker('idle@worker'),
        worker('old@worker', { running: false }),
      ]),
    );
    await openPage();

    expect(within(rowOf('old@worker')).getByText('Offline')).toHaveClass('text-fg-muted');
    expect(within(rowOf('idle@worker')).getByText('Idle')).not.toHaveClass('text-fg-muted');
    expect(within(rowOf('busy@worker')).getByText('Working')).not.toHaveClass('text-fg-muted');
  });

  it('shows an Idle Worker with a sleeping emoji that screen readers skip', async () => {
    server.use(
      workersAnswers([worker('idle@worker'), worker('busy@worker', { current: crawl('i') })]),
    );
    await openPage();

    expect(within(rowOf('idle@worker')).getByText('💤')).toHaveAttribute('aria-hidden', 'true');
    expect(within(rowOf('busy@worker')).queryByText('💤')).toBeNull();
  });

  it('says an Offline Worker stopped for an item that ignored its cancel, and to restart it', async () => {
    server.use(
      workersAnswers([
        worker('mira@worker', {
          running: false,
          servedUser: 'mira',
          lastSeenAt: local(12, 10),
          abandoned: { kind: 'Crawl', ownerName: 'mira' },
        }),
        worker('*@worker', {
          running: false,
          lastSeenAt: local(12, 0),
          abandoned: { kind: 'TokenCleanup', ownerName: null },
        }),
      ]),
    );
    const { container } = await openPage();

    expect(fieldsOf('mira@worker')).toEqual([
      ['Offline because', "Crawl for mira didn't stop when cancelled. Restart the Worker."],
      ['Serves', 'mira'],
      ['Last seen', 'Nov 12, 12:10 PM'],
    ]);
    expect(fieldsOf('*@worker')[0]).toEqual([
      'Offline because',
      "Token cleanup didn't stop when cancelled. Restart the Worker.",
    ]);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('names maintenance work by its kind alone', async () => {
    server.use(
      workersAnswers([
        worker('*@worker', { current: { id: 'item-1', kind: 'TokenCleanup', ownerName: null } }),
      ]),
    );
    await openPage();

    expect(linkOf('*@worker')).toHaveTextContent(/^Token cleanup$/);
  });

  it.each([
    [[worker('busy@worker', { current: crawl('i') })], '1 Worker'],
    [
      [worker('old@worker', { running: false }), worker('gone@worker', { running: false })],
      '2 Workers',
    ],
    [[], '0 Workers'],
  ])('counts every Worker in its heading', async (workers, expected) => {
    server.use(workersAnswers(workers));
    await openPage();

    expect(total()).toBe(expected);
  });

  it("opens the Worker's item, fetched as the admin, even when its page is not loaded", async () => {
    const running = workItem(1, {
      status: 'Running',
      storageConfigId: 'config-1',
      ownerName: 'mira',
    });
    const bearers: (string | null)[] = [];
    server.use(
      workersAnswers([worker('busy@worker', { current: crawl(running.id) })]),
      workItemAnswers(
        (id) => (id === running.id ? running : problemResponse(404, 'not_found')),
        bearers,
      ),
    );
    lists([workItem(3, { kind: 'BurstDetection' })], 'cursor');
    await openPage();

    await press(linkOf('busy@worker'));

    expect(toggles().map((toggle) => toggle.textContent)).toEqual(['Crawl', 'Burst detection']);
    expect(toggleOf('Crawl')).toHaveAttribute('aria-expanded', 'true');
    expect(toggleOf('Crawl')).toHaveFocus();
    expect(bearers).toEqual([`Bearer ${adminSession.accessToken}`]);
  });

  it('opens the item again after its card was closed', async () => {
    const running = workItem(1, { status: 'Running' });
    server.use(
      workersAnswers([worker('busy@worker', { current: crawl(running.id) })]),
      workItemAnswers(() => running),
    );
    lists([running]);
    await openPage();
    await press(linkOf('busy@worker'));
    fireEvent.click(toggleOf('Crawl'));
    expect(toggleOf('Crawl')).toHaveAttribute('aria-expanded', 'false');

    await press(linkOf('busy@worker'));

    expect(toggleOf('Crawl')).toHaveAttribute('aria-expanded', 'true');
  });

  it('leaves the other cards as they were', async () => {
    const running = workItem(2, { status: 'Running' });
    server.use(
      workersAnswers([worker('busy@worker', { current: crawl(running.id) })]),
      workItemAnswers(() => running),
    );
    lists([running, workItem(1, { kind: 'BurstDetection', status: 'Failed' })]);
    await openPage();
    fireEvent.click(toggleOf('Burst detection'));

    await press(linkOf('busy@worker'));
    await press(linkOf('busy@worker'));

    expect(toggleOf('Burst detection')).toHaveAttribute('aria-expanded', 'true');
    expect(toggleOf('Crawl')).toHaveAttribute('aria-expanded', 'true');
  });

  it('says the item has been removed when it is gone (404)', async () => {
    server.use(
      workersAnswers([worker('busy@worker', { current: crawl('gone') })]),
      workItemAnswers(() => problemResponse(404, 'not_found')),
    );
    lists([workItem(3, { kind: 'BurstDetection' })]);
    await openPage();

    await press(linkOf('busy@worker'));

    expect(toggles().map((toggle) => toggle.textContent)).toEqual(['Burst detection']);
    expect(toggleOf('Burst detection')).toHaveAttribute('aria-expanded', 'false');
    expect(
      within(section()).getByText("The Worker's item has finished and been removed."),
    ).toBeVisible();
  });

  it.each([403, 500])(
    'says it could not open the item when the server answers %i',
    async (status) => {
      server.use(
        workersAnswers([worker('busy@worker', { current: crawl('item') })]),
        workItemAnswers(() => problemResponse(status, 'failed')),
      );
      lists([workItem(3, { kind: 'BurstDetection' })]);
      await openPage();

      await press(linkOf('busy@worker'));
      await advance(7_100);

      expect(within(section()).getByText("Couldn't open the Worker's item.")).toBeVisible();
      expect(toggleOf('Burst detection')).toHaveAttribute('aria-expanded', 'false');
    },
  );

  it('says the server is temporarily unavailable when it answers 503 on open', async () => {
    server.use(
      workersAnswers([worker('busy@worker', { current: crawl('item') })]),
      workItemAnswers(() => problemResponse(503, 'service_unavailable')),
    );
    lists([workItem(3, { kind: 'BurstDetection' })]);
    const { container } = await openPage();

    await press(linkOf('busy@worker'));
    await advance(7_100);

    expect(
      within(section()).getByText('Anichron is temporarily unavailable. Try again shortly.'),
    ).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('unfolds the section that holds the item, and leaves the others folded', async () => {
    const running = workItem(4, { status: 'Running', kind: 'BurstDetection' });
    server.use(
      workersAnswers([worker('busy@worker', { current: crawl(running.id) }), worker('idle@w')]),
      workItemAnswers(() => running),
    );
    lists([
      running,
      ...[5, 6, 7, 8, 9].map((n) => workItem(n, { kind: 'TokenCleanup' })),
      ...[1, 2, 3, 10, 11].map((n) => workItem(n, { status: 'Succeeded', kind: 'ProxySweep' })),
    ]);
    await openPage();
    expect(foldIn('Running and up next')).toHaveAttribute('aria-expanded', 'false');

    await press(linkOf('busy@worker'));

    expect(foldIn('Running and up next')).toHaveAttribute('aria-expanded', 'true');
    expect(itemsIn('Running and up next')).toHaveLength(6);
    expect(toggleOf('Burst detection')).toHaveAttribute('aria-expanded', 'true');
    expect(toggleOf('Burst detection')).toHaveFocus();
    expect(foldIn('Finished')).toHaveAttribute('aria-expanded', 'false');
    expect(itemsIn('Finished')).toHaveLength(4);
  });

  it('unfolds Finished when the item has finished meanwhile', async () => {
    const ended = workItem(4, {
      status: 'Succeeded',
      kind: 'BurstDetection',
      updatedAt: '2026-11-12T12:20:00Z',
    });
    server.use(
      workersAnswers([worker('busy@worker', { current: crawl(ended.id) })]),
      workItemAnswers(() => ended),
    );
    lists([
      workItem(4, { status: 'Running', kind: 'BurstDetection' }),
      workItem(5),
      ...[1, 2, 3, 6, 7].map((n) => workItem(n, { status: 'Failed', kind: 'ProxySweep' })),
    ]);
    await openPage();

    await press(linkOf('busy@worker'));

    expect(foldIn('Finished')).toHaveAttribute('aria-expanded', 'true');
    expect(itemsIn('Finished')).toHaveLength(6);
    expect(toggleOf('Burst detection')).toHaveAttribute('aria-expanded', 'true');
    expect(itemsIn('Running and up next')).toHaveLength(1);
  });

  it('shows the first four Workers in their order, and the rest with Show all', async () => {
    server.use(
      workersAnswers([
        worker('a-old@worker', { running: false }),
        worker('b-idle@worker'),
        worker('c-busy@worker', { current: crawl('item-1') }),
        worker('d-idle@worker'),
        worker('e-idle@worker'),
      ]),
    );
    const { container } = await openCollapsed();

    expect(names()).toEqual(['c-busy@worker', 'b-idle@worker', 'd-idle@worker', 'e-idle@worker']);
    expect(total()).toBe('5 Workers');
    expect(await axeResults(container)).toHaveNoViolations();

    await press(within(section()).getByRole('button', { name: 'Show all' }));

    expect(names()).toEqual([
      'c-busy@worker',
      'b-idle@worker',
      'd-idle@worker',
      'e-idle@worker',
      'a-old@worker',
    ]);
  });

  it('shows a short list whole, without Show all', async () => {
    server.use(workersAnswers([worker('idle@worker')]));
    await openCollapsed();

    expect(names()).toEqual(['idle@worker']);
    expect(within(section()).queryByText('Nothing here yet.')).toBeNull();
    expect(screen.queryByRole('button', { name: /^Show all/ })).toBeNull();
  });

  it('reads the Workers as the signed-in admin', async () => {
    const bearers: (string | null)[] = [];
    server.use(workersAnswers([], bearers));
    await openPage();

    expect(bearers).toEqual([`Bearer ${adminSession.accessToken}`]);
  });

  it('says so when no Worker has reported yet', async () => {
    server.use(workersAnswers([]));
    await openPage();

    expect(within(section()).getByText('Nothing here yet.')).toBeVisible();
    expect(within(section()).queryByRole('list')).toBeNull();
  });

  it('reads the Workers again every 15 seconds, so one that stopped shows as Offline', async () => {
    let running = true;
    server.use(workersAnswers(() => [worker('mira@worker', { running, servedUser: 'mira' })]));
    await openPage();
    expect(stateOf('mira@worker')).toBe('Idle');

    running = false;
    await advance(14_999);
    expect(stateOf('mira@worker')).toBe('Idle');

    await advance(100);
    expect(stateOf('mira@worker')).toBe('Offline');
  });

  it('says it could not load the Workers', async () => {
    server.use(workersAnswers(() => problemResponse(500, 'internal')));
    await openPage();
    await advance(7_100);

    expect(within(section()).getByText("Couldn't load the Workers.")).toBeVisible();
    expect(within(section()).queryAllByRole('listitem')).toEqual([]);
  });

  it('names an unreachable server rather than the Workers', async () => {
    server.use(workersAnswers(() => problemResponse(503, 'service_unavailable')));
    await openPage();
    await advance(7_100);

    expect(
      within(section()).getByText("Can't reach Anichron. Check your connection."),
    ).toBeVisible();
  });
});
