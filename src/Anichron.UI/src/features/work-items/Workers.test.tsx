import { screen, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { adminSession, problemResponse, refreshSucceeds } from '../../test/handlers/auth';
import {
  worker,
  workersAnswers,
  workItemEvents,
  workItemPages,
} from '../../test/handlers/work-items';
import { renderApp } from '../../test/render-app';
import { server } from '../../test/server';
import { advance } from '../../test/time';

const local = (hour: number, minute: number, second = 0) =>
  new Date(2026, 10, 12, hour, minute, second).toISOString();

const section = () => screen.getByRole('region', { name: 'Workers' });
const rows = () => within(section()).getAllByRole('listitem');
const rowOf = (name: string) => rows().find((row) => within(row).queryByText(name)) as HTMLElement;
const fieldsOf = (name: string) =>
  within(rowOf(name))
    .getAllByRole('term')
    .map((term) => [term.textContent, term.nextElementSibling?.textContent]);
const stateOf = (name: string) =>
  within(rowOf(name)).getByText(/^(Running|Not running)$/).textContent;

async function openPage() {
  const rendered = renderApp('/admin/work-items');
  await screen.findByRole('region', { name: 'Workers' });
  await advance(0);
  return rendered;
}

beforeEach(() => {
  vi.setSystemTime(new Date(2026, 10, 12, 12, 30));
  server.use(
    refreshSucceeds(adminSession),
    workItemEvents().handler,
    workItemPages(() => ({ items: [] })),
  );
});

describe('the Workers section', () => {
  it('lists each Worker with its state, whose configs it serves, and when it was last seen and started', async () => {
    server.use(
      workersAnswers([
        worker('*@worker', { startedAt: local(8, 0), lastSeenAt: local(12, 29, 55) }),
        worker('mira@worker', {
          servedUser: 'mira',
          startedAt: local(9, 15),
          lastSeenAt: local(12, 29, 58),
        }),
        worker('alice@old', {
          running: false,
          servedUser: 'alice',
          startedAt: local(6, 0),
          lastSeenAt: local(7, 45),
        }),
      ]),
    );
    const { container } = await openPage();

    expect(rows().map((row) => within(row).getAllByText(/@/)[0]?.textContent)).toEqual([
      '*@worker',
      'mira@worker',
      'alice@old',
    ]);
    expect([stateOf('*@worker'), stateOf('mira@worker'), stateOf('alice@old')]).toEqual([
      'Running',
      'Running',
      'Not running',
    ]);
    expect(fieldsOf('*@worker')).toEqual([
      ['Serves', 'All users'],
      ['Last seen', 'Nov 12, 12:29 PM'],
      ['Started', 'Nov 12, 8:00 AM'],
    ]);
    expect(fieldsOf('alice@old')).toEqual([
      ['Serves', 'alice'],
      ['Last seen', 'Nov 12, 7:45 AM'],
      ['Started', 'Nov 12, 6:00 AM'],
    ]);
    expect(within(rowOf('mira@worker')).getByText('Nov 12, 9:15 AM')).toHaveAttribute(
      'dateTime',
      local(9, 15),
    );
    expect(await axeResults(container)).toHaveNoViolations();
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

  it('reads the Workers again every 15 seconds, so one that stopped shows as not running', async () => {
    let running = true;
    server.use(workersAnswers(() => [worker('mira@worker', { running, servedUser: 'mira' })]));
    await openPage();
    expect(stateOf('mira@worker')).toBe('Running');

    running = false;
    await advance(14_999);
    expect(stateOf('mira@worker')).toBe('Running');

    await advance(100);
    expect(stateOf('mira@worker')).toBe('Not running');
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
