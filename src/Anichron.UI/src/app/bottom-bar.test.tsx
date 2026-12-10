import { screen, within } from '@testing-library/react';
import type { RequestHandler } from 'msw';
import { describe, expect, it } from 'vitest';
import { axeResults } from '../test/axe';
import { adminSession, refreshSucceeds } from '../test/handlers/auth';
import { memory, onThisDayAnswers, todayAnd, yearGroup } from '../test/handlers/flashbacks';
import { hiddenAnswers } from '../test/handlers/hidden';
import { softDeletedAnswers } from '../test/handlers/soft-deleted';
import { storageConfigsAnswers } from '../test/handlers/storage-configs';
import { userAnswer, userDetail, usersAnswer, viewingAdmin } from '../test/handlers/users';
import {
  workItemCounts,
  workItemEvents,
  workItemPages,
  workersAnswers,
  workSchedulesAnswers,
} from '../test/handlers/work-items';
import { renderApp } from '../test/render-app';
import { server } from '../test/server';

const cleo = userDetail({ id: '0199a1b2-c3d4-7e5f-8a9b-0000000000c1', username: 'cleo' });

interface Shown {
  path: string;
  title: string | RegExp;
  handlers?: RequestHandler[];
}

const settingsArea: Shown[] = [
  { path: '/settings', title: 'Settings' },
  {
    path: '/hidden',
    title: 'Hidden memories',
    handlers: [hiddenAnswers(() => ({ items: [], next: null }))],
  },
  {
    path: '/removed',
    title: 'Removed memories',
    handlers: [softDeletedAnswers(() => ({ items: [], next: null }))],
  },
  { path: '/settings/password', title: 'Change password' },
];

const adminArea: Shown[] = [
  { path: '/admin', title: 'Admin' },
  { path: '/admin/users', title: 'Users', handlers: [usersAnswer(() => [viewingAdmin])] },
  { path: '/admin/users/new', title: 'Create user' },
  { path: `/admin/users/${cleo.id}`, title: 'cleo', handlers: [userAnswer(() => cleo)] },
  {
    path: '/admin/storage',
    title: 'Storage',
    handlers: [storageConfigsAnswers([]), usersAnswer(() => [viewingAdmin])],
  },
  {
    path: '/admin/work-items',
    title: 'Work queue',
    handlers: [
      workItemEvents().handler,
      workItemPages(() => ({})),
      workItemCounts({ active: 0, finished: 0 }),
      workersAnswers([]),
      workSchedulesAnswers([]),
    ],
  },
];

async function open({ path, title, handlers = [] }: Shown) {
  server.use(refreshSucceeds(adminSession), ...handlers);
  const rendered = renderApp(path);
  expect(await screen.findByRole('heading', { level: 1, name: title })).toBeVisible();
  return rendered;
}

function currentTabs() {
  return within(screen.getByRole('navigation'))
    .getAllByRole('link', { current: 'page' })
    .map((link) => link.textContent);
}

const screens = [
  { path: '/', title: /On This Day/, tab: 'Today' },
  ...settingsArea.map((shown) => ({ ...shown, tab: 'Settings' })),
  ...adminArea.map((shown) => ({ ...shown, tab: 'Admin' })),
];

describe('the lit bottom-bar tab', () => {
  it.each(screens)('is $tab alone on $path', async ({ tab, ...shown }) => {
    const { container } = await open(shown);

    expect(currentTabs()).toEqual([tab]);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('is Today alone under a story, which the bar shows during its transitions', async () => {
    server.use(
      refreshSucceeds(adminSession),
      onThisDayAnswers(todayAnd(['2024-11-11'], () => [yearGroup(2023, memory('a', 2023))])),
    );
    const { container } = renderApp('/day/2024-11-11?year=2023');
    await screen.findByRole('dialog', { name: 'Flashback from November 11' });

    expect(
      within(screen.getByRole('navigation', { hidden: true }))
        .getAllByRole('link', { hidden: true, current: 'page' })
        .map((link) => link.textContent),
    ).toEqual(['Today']);
    expect(await axeResults(container)).toHaveNoViolations();
  });
});
