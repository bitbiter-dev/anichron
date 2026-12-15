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
const heading = () => within(section()).getByRole('heading').textContent;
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

const toggles = () =>
  within(screen.getByRole('main'))
    .getAllByRole('button')
    .filter((button) => button.hasAttribute('aria-expanded'));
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
  for (const stack of screen.queryAllByRole('button', { name: /^Show all \d+ Workers$/ }))
    await press(stack);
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

    expect(heading()).toBe('Workers · 1 working, 2 idle, 1 offline');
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

  it('pulses a Working title, or shows it in the accent colour under reduced motion', async () => {
    server.use(
      workersAnswers([worker('busy@worker', { current: crawl('item-1') }), worker('idle@worker')]),
    );
    await openPage();

    expect(titleOf('busy@worker')).toHaveClass(
      'motion-safe:animate-pulse',
      'motion-reduce:text-accent',
    );
    expect(titleOf('idle@worker')).not.toHaveClass('motion-safe:animate-pulse');
    expect(titleOf('idle@worker')).not.toHaveClass('motion-reduce:text-accent');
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
    [[worker('busy@worker', { current: crawl('i') })], 'Workers · 1 working'],
    [[worker('idle@worker')], 'Workers · 1 idle'],
    [
      [worker('old@worker', { running: false }), worker('gone@worker', { running: false })],
      'Workers · 2 offline',
    ],
    [[], 'Workers'],
  ])('counts only the states some Worker is in', async (workers, expected) => {
    server.use(workersAnswers(workers));
    await openPage();

    expect(heading()).toBe(expected);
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

  it('expands the section that holds the item, and leaves the others collapsed', async () => {
    const running = workItem(4, { status: 'Running', kind: 'BurstDetection' });
    server.use(
      workersAnswers([worker('busy@worker', { current: crawl(running.id) }), worker('idle@w')]),
      workItemAnswers(() => running),
    );
    lists([
      running,
      workItem(5),
      workItem(6, { kind: 'TokenCleanup' }),
      workItem(1, { status: 'Succeeded', kind: 'ProxySweep' }),
      workItem(2, { status: 'Failed', kind: 'ProxySweep' }),
    ]);
    await openPage();
    expect(screen.queryByRole('list', { name: 'Running and up next' })).toBeNull();

    await press(linkOf('busy@worker'));

    expect(screen.getByRole('list', { name: 'Running and up next' })).toBeVisible();
    expect(toggleOf('Burst detection')).toHaveAttribute('aria-expanded', 'true');
    expect(toggleOf('Burst detection')).toHaveFocus();
    expect(screen.getByRole('button', { name: 'Show all 2 finished items' })).toBeVisible();
  });

  it('expands Finished when the item has finished meanwhile', async () => {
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
      workItem(1, { status: 'Succeeded', kind: 'ProxySweep' }),
      workItem(2, { status: 'Failed', kind: 'ProxySweep' }),
    ]);
    await openPage();

    await press(linkOf('busy@worker'));

    expect(screen.getByRole('list', { name: 'Finished' }).children).toHaveLength(3);
    expect(toggleOf('Burst detection')).toHaveAttribute('aria-expanded', 'true');
    expect(screen.queryByRole('list', { name: 'Running and up next' })).toBeNull();
  });

  it('stacks two Workers or more behind the first in their order, as one button', async () => {
    server.use(
      workersAnswers([
        worker('a-old@worker', { running: false }),
        worker('b-idle@worker'),
        worker('c-busy@worker', { current: crawl('item-1') }),
      ]),
    );
    const { container } = await openCollapsed();

    const stack = screen.getByRole('button', { name: 'Show all 3 Workers' });
    expect(stack).toBeEmptyDOMElement();
    expect(within(section()).getByText('c-busy@worker')).toBeInTheDocument();
    expect(within(section()).queryByText('b-idle@worker')).toBeNull();
    expect(within(section()).getByText('Crawl for mira')).toBeInTheDocument();
    expect(within(section()).getAllByRole('button')).toEqual([stack]);
    expect(within(section()).getByText('+2 more')).toBeInTheDocument();
    expect(within(section()).queryByRole('list')).toBeNull();
    expect(heading()).toBe('Workers · 1 working, 1 idle, 1 offline');
    expect(await axeResults(container)).toHaveNoViolations();

    await press(stack);

    expect(names()).toEqual(['c-busy@worker', 'b-idle@worker', 'a-old@worker']);
  });

  it('shows a lone Worker as it is, without a stack', async () => {
    server.use(workersAnswers([worker('idle@worker')]));
    await openCollapsed();

    expect(names()).toEqual(['idle@worker']);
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

    expect(within(section()).getByText('No Worker has reported yet.')).toBeVisible();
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
