import { fireEvent, screen, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../../test/axe';
import { adminSession, problemResponse, refreshSucceeds } from '../../../test/handlers/auth';
import {
  ownerLine,
  schedule,
  scheduleLine,
  workersAnswers,
  workItem,
  workItemAnswers,
  workItemCounts,
  workItemEvents,
  workItemPages,
  workSchedulesAnswers,
} from '../../../test/handlers/work-items';
import { renderApp } from '../../../test/render-app';
import { server } from '../../../test/server';
import { advance } from '../../../test/time';

const local = (day: number, hour: number, minute: number) =>
  new Date(2026, 10, day, hour, minute).toISOString();

const section = () => screen.getByRole('region', { name: 'Schedules' });
const rows = () => within(section()).getAllByRole('listitem');
const rowOf = (kind: string) =>
  rows().find((row) => within(row).getByRole('heading').textContent === kind) as HTMLElement;
const textOf = (kind: string) => rowOf(kind).textContent;
const warned = (kind: string) => rowOf(kind).querySelector('.lucide-triangle-alert') !== null;
const toggleOf = (kind: string) => within(rowOf(kind)).getByRole('button', { name: kind });
const linesOf = (kind: string) =>
  within(rowOf(kind))
    .getAllByRole('term')
    .map((term) => [term.textContent, term.nextElementSibling?.textContent]);

async function press(button: HTMLElement) {
  fireEvent.click(button);
  for (let step = 0; step < 5; step++) await advance(0);
  await advance(1000);
}

async function openCollapsed() {
  const rendered = renderApp('/admin/work-items');
  await screen.findByRole('region', { name: 'Schedules' });
  await advance(0);
  return rendered;
}

async function openPage() {
  const rendered = await openCollapsed();
  const stack = screen.queryByRole('button', { name: /^Show all \d+ schedules$/ });
  if (stack) await press(stack);
  return rendered;
}

const crawl = (...lines: ReturnType<typeof scheduleLine>[]) => schedule('Crawl', 4, lines);
const cleanup = (line = scheduleLine()) => schedule('TokenCleanup', 24, [line]);

beforeEach(() => {
  vi.setSystemTime(new Date(2026, 10, 12, 12, 30));
  server.use(
    refreshSucceeds(adminSession),
    workItemEvents().handler,
    workItemPages(() => ({ items: [] })),
    workItemCounts({ active: 0, finished: 0 }),
    workersAnswers([]),
  );
});

describe('the Schedules section', () => {
  it('sits between Running and up next and Finished', async () => {
    server.use(workSchedulesAnswers([cleanup()]));
    await openPage();

    expect(
      within(screen.getByRole('main'))
        .getAllByRole('heading', { level: 2 })
        .map((heading) => heading.textContent),
    ).toEqual(['Workers', 'Running and up next', 'Schedules', 'Finished']);
  });

  it("lists each kind with its interval and its soonest owner's next run", async () => {
    server.use(
      workSchedulesAnswers([
        crawl(
          ownerLine('alice', 'alice-1', { nextAt: local(12, 15, 5) }),
          ownerLine('mira', 'mira-1', { nextAt: local(12, 12, 48) }),
        ),
        schedule('BurstDetection', 28, [ownerLine('mira', 'mira-1', { nextAt: local(13, 9, 0) })]),
        schedule('WorkItemRetention', 48, [scheduleLine({ nextAt: local(12, 20, 0) })]),
      ]),
    );
    const { container } = await openPage();

    expect(rows().map((row) => within(row).getByRole('heading').textContent)).toEqual([
      'Crawl',
      'Burst detection',
      'Work item retention',
    ]);
    expect(textOf('Crawl')).toBe('CrawlEvery 4 hNext: mira around 12:48 PM');
    expect(textOf('Burst detection')).toBe(
      'Burst detectionEvery 1 d 4 hNext: mira around Nov 13, 9:00 AM',
    );
    expect(textOf('Work item retention')).toBe('Work item retentionEvery 2 dNext around 8:00 PM');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it("expands a kind into each owner's next run, soonest first, with no worker running first", async () => {
    server.use(
      workSchedulesAnswers([
        crawl(
          ownerLine('alice', 'alice-1', { nextAt: local(12, 15, 5) }),
          ownerLine('mira', 'mira-2', {
            rootPath: '/data/originals/mira/phone',
            nextAt: local(12, 13, 0),
          }),
          ownerLine('ben', 'ben-1', { nextAt: local(12, 10, 0), state: 'Due' }),
          ownerLine('noor', 'noor-1', { nextAt: null, state: 'Due' }),
          ownerLine('mira', 'mira-1', {
            rootPath: '/data/originals/mira/photos',
            nextAt: local(12, 11, 0),
            state: 'Active',
            workItemId: 'item-1',
          }),
          ownerLine('zoe', 'zoe-1', { nextAt: local(12, 14, 0), served: false }),
        ),
      ]),
    );
    const { container } = await openPage();
    expect(toggleOf('Crawl')).toHaveAttribute('aria-expanded', 'false');
    expect(textOf('Crawl')).toBe('CrawlEvery 4 hNo worker running for zoe');
    expect(warned('Crawl')).toBe(true);

    await press(toggleOf('Crawl'));

    expect(toggleOf('Crawl')).toHaveAttribute('aria-expanded', 'true');
    expect(linesOf('Crawl')).toEqual([
      ['zoe', 'No worker running for zoe'],
      ['mira · /data/originals/mira/photos', 'Now'],
      ['noor', 'Due now'],
      ['ben', 'Due now'],
      ['mira · /data/originals/mira/phone', 'Next around 1:00 PM'],
      ['alice', 'Next around 3:05 PM'],
    ]);
    expect(await axeResults(container)).toHaveNoViolations();

    await press(toggleOf('Crawl'));

    expect(within(rowOf('Crawl')).queryAllByRole('term')).toEqual([]);
  });

  it('shows an active run as Now and a due one as Due now on the collapsed row', async () => {
    server.use(
      workSchedulesAnswers([
        crawl(
          ownerLine('alice', 'alice-1', { state: 'Due', nextAt: local(12, 9, 0) }),
          ownerLine('mira', 'mira-1', { state: 'Active', workItemId: 'item-1' }),
        ),
        schedule('BurstDetection', 4, [ownerLine('mira', 'mira-1', { state: 'Due' })]),
        cleanup(scheduleLine({ state: 'Due', nextAt: null })),
        schedule('WorkItemRetention', 24, [
          scheduleLine({ state: 'Active', workItemId: 'item-2' }),
        ]),
      ]),
    );
    await openPage();

    expect(textOf('Crawl')).toBe('CrawlEvery 4 hNow: mira');
    expect(textOf('Burst detection')).toBe('Burst detectionEvery 4 hDue now: mira');
    expect(textOf('Token cleanup')).toBe('Token cleanupEvery 1 dDue now');
    expect(textOf('Work item retention')).toBe('Work item retentionEvery 1 dNow');
  });

  it('gives a maintenance kind no owner lines to expand', async () => {
    server.use(workSchedulesAnswers([cleanup(), crawl(ownerLine('mira', 'mira-1'))]));
    await openPage();

    expect(
      within(rowOf('Token cleanup')).queryByRole('button', { name: 'Token cleanup' }),
    ).toBeNull();
    expect(toggleOf('Crawl')).toBeVisible();
  });

  it('says a per-config kind has no storage configs yet', async () => {
    server.use(workSchedulesAnswers([crawl(), cleanup()]));
    await openPage();

    expect(textOf('Crawl')).toBe('CrawlEvery 4 hNo storage configs yet.');
    expect(warned('Crawl')).toBe(false);
    expect(within(rowOf('Crawl')).queryByRole('button', { name: 'Crawl' })).toBeNull();
  });

  it("opens a running schedule's item from Now, in its section", async () => {
    const running = workItem(1, {
      status: 'Running',
      storageConfigId: 'mira-1',
      ownerName: 'mira',
    });
    const bearers: (string | null)[] = [];
    server.use(
      workItemAnswers(
        (id) => (id === running.id ? running : problemResponse(404, 'not_found')),
        bearers,
      ),
      workSchedulesAnswers([
        crawl(ownerLine('mira', 'mira-1', { state: 'Active', workItemId: running.id })),
        cleanup(scheduleLine({ state: 'Active', workItemId: running.id })),
      ]),
    );
    await openPage();
    await press(toggleOf('Crawl'));

    await press(within(rowOf('Crawl')).getByRole('button', { name: 'Now' }));

    const opened = within(screen.getByRole('region', { name: 'Running and up next' })).getByRole(
      'button',
      { name: 'Crawl', expanded: true },
    );
    expect(opened).toHaveFocus();
    expect(bearers).toEqual([`Bearer ${adminSession.accessToken}`]);

    await press(within(rowOf('Token cleanup')).getByRole('button', { name: 'Now' }));

    expect(bearers).toHaveLength(2);
  });

  it("says it could not open a schedule's item", async () => {
    server.use(
      workItemAnswers(() => problemResponse(500, 'internal')),
      workSchedulesAnswers([cleanup(scheduleLine({ state: 'Active', workItemId: 'item-1' }))]),
    );
    await openPage();

    await press(within(rowOf('Token cleanup')).getByRole('button', { name: 'Now' }));

    expect(within(section()).getByText("Couldn't open the schedule's item.")).toBeVisible();
  });

  it("says the schedule's item has been removed when it is gone (404)", async () => {
    server.use(
      workItemAnswers(() => problemResponse(404, 'not_found')),
      workSchedulesAnswers([cleanup(scheduleLine({ state: 'Active', workItemId: 'item-1' }))]),
    );
    const { container } = await openPage();

    await press(within(rowOf('Token cleanup')).getByRole('button', { name: 'Now' }));

    expect(
      within(section()).getByText("The schedule's item has finished and been removed."),
    ).toBeVisible();
    expect(
      within(screen.getByRole('region', { name: 'Running and up next' })).queryByRole('button', {
        expanded: true,
      }),
    ).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('says the server is temporarily unavailable when it answers 503 on open', async () => {
    server.use(
      workItemAnswers(() => problemResponse(503, 'service_unavailable')),
      workSchedulesAnswers([cleanup(scheduleLine({ state: 'Active', workItemId: 'item-1' }))]),
    );
    const { container } = await openPage();

    await press(within(rowOf('Token cleanup')).getByRole('button', { name: 'Now' }));
    await advance(7_100);

    expect(
      within(section()).getByText('Anichron is temporarily unavailable. Try again shortly.'),
    ).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('collapses into a stack whose top card is the soonest, one with no worker running first', async () => {
    server.use(
      workSchedulesAnswers([
        cleanup(scheduleLine({ state: 'Due', nextAt: null })),
        crawl(ownerLine('mira', 'mira-1', { nextAt: local(12, 16, 0) })),
        schedule('BurstDetection', 4, [
          ownerLine('mira', 'mira-1', { nextAt: local(12, 13, 0) }),
          ownerLine('zoe', 'zoe-1', { nextAt: local(12, 18, 0), served: false }),
        ]),
        schedule('CompactPreview', 4, []),
      ]),
    );
    const { container } = await openCollapsed();

    const stack = screen.getByRole('button', { name: 'Show all 4 schedules' });
    expect(stack).toBeEmptyDOMElement();
    expect(within(section()).getByText('Burst detection')).toBeInTheDocument();
    expect(within(section()).getByText('No worker running for zoe')).toBeInTheDocument();
    expect(within(section()).getByText('+3 more')).toBeInTheDocument();
    expect(within(section()).queryByRole('list')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();

    await press(stack);

    expect(rows()).toHaveLength(4);
  });

  it('tops the stack with the soonest schedule when every owner is served', async () => {
    server.use(
      workSchedulesAnswers([
        crawl(ownerLine('mira', 'mira-1', { nextAt: local(12, 16, 0) })),
        schedule('WorkItemRetention', 24, [scheduleLine({ nextAt: local(12, 14, 0) })]),
        schedule('BurstDetection', 4, [ownerLine('mira', 'mira-1', { nextAt: local(12, 15, 0) })]),
      ]),
    );
    await openCollapsed();

    const stack = screen.getByRole('button', { name: 'Show all 3 schedules' });
    expect(within(section()).getByText('Work item retention')).toBeInTheDocument();
    expect(within(section()).getByText('Next around 2:00 PM')).toBeInTheDocument();
    expect(within(section()).getAllByRole('button')).toEqual([stack]);
  });

  it('shows a lone schedule as it is, without a stack', async () => {
    server.use(workSchedulesAnswers([cleanup()]));
    await openCollapsed();

    expect(rows()).toHaveLength(1);
    expect(screen.queryByRole('button', { name: /schedules$/ })).toBeNull();
  });

  it('reads the schedules again every 15 seconds', async () => {
    let state: 'Upcoming' | 'Due' = 'Upcoming';
    server.use(
      workSchedulesAnswers(() => [cleanup(scheduleLine({ state, nextAt: local(12, 16, 0) }))]),
    );
    await openPage();
    expect(textOf('Token cleanup')).toBe('Token cleanupEvery 1 dNext around 4:00 PM');

    state = 'Due';
    await advance(14_999);
    expect(textOf('Token cleanup')).toBe('Token cleanupEvery 1 dNext around 4:00 PM');

    await advance(100);
    expect(textOf('Token cleanup')).toBe('Token cleanupEvery 1 dDue now');
  });

  it('says it could not load the schedules', async () => {
    server.use(workSchedulesAnswers(() => problemResponse(500, 'internal')));
    await openPage();
    await advance(7_100);

    expect(within(section()).getByText("Couldn't load the schedules.")).toBeVisible();
    expect(within(section()).queryAllByRole('listitem')).toEqual([]);
  });

  it('reads the schedules as the signed-in admin', async () => {
    const bearers: (string | null)[] = [];
    server.use(workSchedulesAnswers([cleanup()], bearers));
    await openPage();

    expect(bearers).toEqual([`Bearer ${adminSession.accessToken}`]);
  });

  it('names an unreachable server rather than the schedules', async () => {
    server.use(workSchedulesAnswers(() => problemResponse(503, 'service_unavailable')));
    await openPage();
    await advance(7_100);

    expect(
      within(section()).getByText("Can't reach Anichron. Check your connection."),
    ).toBeVisible();
  });
});
