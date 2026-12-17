import { fireEvent, screen, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../../test/axe';
import { holdExits } from '../../../test/exits';
import { motions } from '../../../test/reduced-motion';
import { adminSession, problemResponse, refreshSucceeds } from '../../../test/handlers/auth';
import {
  ownerLine,
  schedule,
  scheduleLine,
  type ScheduleSave,
  workersAnswers,
  workItemCounts,
  workItemEvents,
  workItemPages,
  workScheduleSaves,
  workSchedulesAnswers,
} from '../../../test/handlers/work-items';
import { renderApp } from '../../../test/render-app';
import { server } from '../../../test/server';
import { advance, user } from '../../../test/time';

const local = (day: number, hour: number, minute: number) =>
  new Date(2026, 10, day, hour, minute).toISOString();

const section = () => screen.getByRole('region', { name: 'Schedules' });
const rowOf = (kind: string) =>
  within(section())
    .getAllByRole('listitem')
    .find((row) => within(row).getByRole('heading').textContent.startsWith(kind)) as HTMLElement;
const dialog = () => screen.getByRole('dialog');
const field = (name: 'Days' | 'Hours') => within(dialog()).getByRole('textbox', { name });
const step = (name: 'Increase' | 'Decrease', of: 'Days' | 'Hours') =>
  within(dialog()).getByRole('button', { name: `${name} ${of}` });
const save = () => within(dialog()).getByRole('button', { name: 'Save' });
const readBack = () => within(dialog()).getByRole('status').textContent;

async function settle() {
  for (let pass = 0; pass < 5; pass++) await advance(0);
}

async function press(button: HTMLElement) {
  fireEvent.click(button);
  await settle();
}

async function openPage() {
  const rendered = renderApp('/admin/work-items');
  await screen.findByRole('region', { name: 'Schedules' });
  await settle();
  const stack = screen.queryByRole('button', { name: /^Show all \d+ schedules$/ });
  if (stack) {
    await press(stack);
    await advance(1000);
  }
  return rendered;
}

async function edit(kind: string) {
  await press(within(rowOf(kind)).getByRole('button', { name: `Edit ${kind}` }));
}

async function type(name: 'Days' | 'Hours', value: string) {
  const input = field(name);
  await user().clear(input);
  await user().type(input, value);
  fireEvent.blur(input);
  await settle();
}

const cleanup = (line = scheduleLine({ nextAt: local(13, 16, 30) }), hours = 28) =>
  schedule('TokenCleanup', hours, [line]);
const crawl = (...lines: ReturnType<typeof scheduleLine>[]) => schedule('Crawl', 4, lines);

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

describe("editing a schedule's interval", () => {
  it('opens on the current interval in days and hours, read back with its next run', async () => {
    server.use(workSchedulesAnswers([cleanup()]));
    const { container } = await openPage();

    await edit('Token cleanup');

    expect(within(dialog()).getByRole('heading').textContent).toBe('Token cleanup interval');
    expect(field('Days')).toHaveValue('1');
    expect(field('Hours')).toHaveValue('4');
    expect(readBack()).toBe('Every 1 day and 4 hours · next around Nov 13, 4:30 PM');
    expect(save()).toBeEnabled();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('reads back the next run moved by the chosen interval from the last finish', async () => {
    server.use(workSchedulesAnswers([cleanup()]));
    await openPage();
    await edit('Token cleanup');

    await press(step('Increase', 'Hours'));

    expect(field('Hours')).toHaveValue('5');
    expect(readBack()).toBe('Every 1 day and 5 hours · next around Nov 13, 5:30 PM');
  });

  it('reads back whole days without hours', async () => {
    server.use(workSchedulesAnswers([cleanup()]));
    await openPage();
    await edit('Token cleanup');

    await type('Hours', '0');
    expect(readBack()).toBe('Every 1 day · next around Nov 13, 12:30 PM');
    await press(step('Increase', 'Days'));
    expect(readBack()).toBe('Every 2 days · next around Nov 14, 12:30 PM');
  });

  it("reads back Due now when the new next run has passed, and the time alone when it is today's", async () => {
    server.use(
      workSchedulesAnswers([crawl(ownerLine('mira', 'mira-1', { nextAt: local(12, 13, 0) }))]),
    );
    await openPage();
    await edit('Crawl');

    expect(readBack()).toBe('Every 4 hours · next around 1:00 PM');
    await type('Hours', '1');

    expect(readBack()).toBe('Every 1 hour · due now');
  });

  it('reads back due now when the new next run is this very minute', async () => {
    server.use(
      workSchedulesAnswers([crawl(ownerLine('mira', 'mira-1', { nextAt: local(12, 14, 30) }))]),
    );
    await openPage();
    await edit('Crawl');

    vi.setSystemTime(new Date(2026, 10, 12, 12, 30));
    await type('Hours', '2');

    expect(readBack()).toBe('Every 2 hours · due now');
  });

  it('reads back Due now for a schedule that never ran, and Now for a running one', async () => {
    server.use(
      workSchedulesAnswers([
        cleanup(scheduleLine({ nextAt: null, state: 'Due' })),
        crawl(ownerLine('mira', 'mira-1', { state: 'Active', workItemId: 'x' })),
      ]),
    );
    await openPage();

    await edit('Token cleanup');
    expect(readBack()).toBe('Every 1 day and 4 hours · due now');
    await press(within(dialog()).getByRole('button', { name: 'Cancel' }));

    await edit('Crawl');
    expect(readBack()).toBe('Every 4 hours · running now');
  });

  it('reads back the interval alone for a kind with no storage configs', async () => {
    server.use(workSchedulesAnswers([crawl()]));
    await openPage();

    await edit('Crawl');

    expect(readBack()).toBe('Every 4 hours');
  });

  it('stops + and − at the limits of each field without touching the other', async () => {
    server.use(workSchedulesAnswers([cleanup(undefined, 743)]));
    await openPage();
    await edit('Token cleanup');

    expect(field('Days')).toHaveValue('30');
    expect(field('Hours')).toHaveValue('23');
    expect(step('Increase', 'Days')).toBeDisabled();
    expect(step('Increase', 'Hours')).toBeDisabled();
    expect(step('Decrease', 'Hours')).toBeEnabled();

    await type('Days', '0');
    await type('Hours', '0');

    expect(step('Decrease', 'Days')).toBeDisabled();
    expect(step('Decrease', 'Hours')).toBeDisabled();
    expect(step('Increase', 'Days')).toBeEnabled();
    await press(step('Increase', 'Hours'));
    expect(field('Days')).toHaveValue('0');
    expect(field('Hours')).toHaveValue('1');
    expect(save()).toBeEnabled();
  });

  it('clamps typed values to the limits', async () => {
    server.use(workSchedulesAnswers([cleanup()]));
    await openPage();
    await edit('Token cleanup');

    await type('Days', '99');
    await type('Hours', '40');

    expect(field('Days')).toHaveValue('30');
    expect(field('Hours')).toHaveValue('23');
    expect(readBack()).toBe('Every 30 days and 23 hours · next around Dec 13, 11:30 AM');
  });

  it('takes an emptied field as zero', async () => {
    server.use(workSchedulesAnswers([cleanup()]));
    await openPage();
    await edit('Token cleanup');

    await user().clear(field('Days'));
    fireEvent.blur(field('Days'));
    await settle();

    expect(readBack()).toBe('Every 4 hours · next around 4:30 PM');
  });

  it('steps a field by keyboard', async () => {
    server.use(workSchedulesAnswers([cleanup()]));
    await openPage();
    await edit('Token cleanup');

    field('Days').focus();
    await user().keyboard('{ArrowUp}');
    await settle();

    expect(field('Days')).toHaveValue('2');
  });

  it('asks for at least 1 hour and disables Save when both fields are zero', async () => {
    server.use(workSchedulesAnswers([cleanup()]));
    const { container } = await openPage();
    await edit('Token cleanup');

    await type('Days', '0');
    await type('Hours', '0');

    expect(within(dialog()).getByText('Choose at least 1 hour')).toBeInTheDocument();
    expect(save()).toBeDisabled();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('saves the interval in hours and shows it in Schedules without a reload', async () => {
    const saves: ScheduleSave[] = [];
    let reads = 0;
    server.use(
      workSchedulesAnswers(() => {
        reads++;
        return [crawl(ownerLine('mira', 'mira-1', { nextAt: local(12, 13, 0) })), cleanup()];
      }),
      workScheduleSaves(
        ({ intervalHours }) => cleanup(scheduleLine({ nextAt: local(13, 17, 30) }), intervalHours),
        saves,
      ),
    );
    await openPage();
    await edit('Token cleanup');
    await press(step('Increase', 'Hours'));

    await press(save());

    expect(saves).toEqual([{ kind: 'TokenCleanup', intervalHours: 29 }]);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(rowOf('Token cleanup').textContent).toBe(
      'Token cleanupEvery 1 d 5 hNext around Nov 13, 5:30 PM',
    );
    expect(rowOf('Crawl').textContent).toBe('CrawlEvery 4 hNext: mira around 1:00 PM');
    expect(reads).toBe(1);
  });

  it('closes on Cancel without saving', async () => {
    const saves: ScheduleSave[] = [];
    server.use(
      workSchedulesAnswers([cleanup()]),
      workScheduleSaves(() => cleanup(), saves),
    );
    await openPage();
    await edit('Token cleanup');
    await press(step('Increase', 'Hours'));

    await press(within(dialog()).getByRole('button', { name: 'Cancel' }));

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(saves).toEqual([]);
    await edit('Token cleanup');
    expect(field('Hours')).toHaveValue('4');
  });

  it("names the server's bounds when it refuses the interval", async () => {
    server.use(
      workSchedulesAnswers([cleanup()]),
      workScheduleSaves(() => problemResponse(400, 'invalid_schedule_interval')),
    );
    await openPage();
    await edit('Token cleanup');

    await press(save());

    expect(within(dialog()).getByRole('alert').textContent).toBe(
      'The interval must be from 1 hour to 30 days and 23 hours.',
    );
  });

  it('says it could not save on any other failure, and keeps the dialog open', async () => {
    server.use(
      workSchedulesAnswers([cleanup()]),
      workScheduleSaves(() => problemResponse(404, 'not_found')),
    );
    await openPage();
    await edit('Token cleanup');

    await press(save());

    expect(within(dialog()).getByRole('alert').textContent).toBe("Couldn't save the interval.");
    await press(step('Increase', 'Hours'));
    expect(within(dialog()).queryByRole('alert')).not.toBeInTheDocument();
  });

  it('keeps its title, interval and failure while it closes, and saves no more', async () => {
    const saves: ScheduleSave[] = [];
    server.use(
      workSchedulesAnswers([cleanup()]),
      workScheduleSaves(() => problemResponse(500, 'internal'), saves),
    );
    const exits = holdExits();
    await openPage();
    await edit('Token cleanup');
    await press(step('Increase', 'Hours'));
    await press(save());

    await press(within(dialog()).getByRole('button', { name: 'Cancel' }));

    expect(within(dialog()).getByRole('heading').textContent).toBe('Token cleanup interval');
    expect(field('Hours')).toHaveValue('5');
    expect(within(dialog()).getByRole('alert').textContent).toBe("Couldn't save the interval.");
    await press(save());
    expect(saves).toHaveLength(1);
    exits.finish();
    await settle();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it.each(motions)('is gone once cancelled under %s', async (_, motion) => {
    motion();
    server.use(workSchedulesAnswers([cleanup()]));
    const { container } = await openPage();
    await edit('Token cleanup');

    await press(within(dialog()).getByRole('button', { name: 'Cancel' }));

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('forgets a failed save once the dialog closes', async () => {
    server.use(
      workSchedulesAnswers([cleanup()]),
      workScheduleSaves(() => problemResponse(500, 'internal')),
    );
    await openPage();
    await edit('Token cleanup');
    await press(save());
    expect(within(dialog()).getByRole('alert')).toBeInTheDocument();

    await press(within(dialog()).getByRole('button', { name: 'Cancel' }));
    await edit('Token cleanup');

    expect(within(dialog()).queryByRole('alert')).not.toBeInTheDocument();
  });
});
