import { act, fireEvent, screen, within } from '@testing-library/react';
import type { RequestHandler } from 'msw';
import { describe, expect, it, vi } from 'vitest';
import { axeResults } from '../test/axe';
import { adminSession, miraSession, refreshSucceeds } from '../test/handlers/auth';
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
import { browserHistoryAt, browserTraversal } from '../test/browser-history';
import { server } from '../test/server';
import { advance, user } from '../test/time';
import { homeHeadline } from '../test/home';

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
  { path: '/settings/animations', title: 'Animations' },
];

const adminArea: Shown[] = [
  {
    path: '/admin',
    title: 'Admin',
    handlers: [usersAnswer(() => [viewingAdmin]), storageConfigsAnswers([]), workersAnswers([])],
  },
  {
    path: `/admin/users/${cleo.id}`,
    title: 'cleo',
    handlers: [userAnswer(() => cleo), storageConfigsAnswers([])],
  },
  { path: '/admin/users/new', title: 'New user' },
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
    .map((link) => link.getAttribute('aria-label'));
}

const knob = (options = {}) =>
  within(screen.getByRole('navigation', options)).queryByTestId('tab-knob');

const placeOf: Record<string, string> = {
  Today: 'translateX(0%)',
  Settings: 'translateX(100%)',
  Admin: 'translateX(200%)',
};

const screens = [
  {
    path: '/',
    title: homeHeadline,
    tab: 'Today',
  },
  ...settingsArea.map((shown) => ({ ...shown, tab: 'Settings' })),
  ...adminArea.map((shown) => ({ ...shown, tab: 'Admin' })),
];

describe('the lit bottom-bar tab', () => {
  it.each(screens)('is $tab alone on $path', async ({ tab, ...shown }) => {
    const { container } = await open(shown);

    expect(currentTabs()).toEqual([tab]);
    expect(knob()).toHaveStyle({ transform: placeOf[tab] });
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
        .map((link) => link.getAttribute('aria-label')),
    ).toEqual(['Today']);
    expect(knob({ hidden: true })).toHaveStyle({ transform: placeOf.Today });
    expect(await axeResults(container)).toHaveNoViolations();
  });
});

const titled = ['/settings/password', '/settings/animations'];

describe('the plain strip behind the status bar', () => {
  const hubs = ['/settings', '/admin'];

  it.each(screens)('shows on $path unless it is a hub or has a top bar', async (shown) => {
    await open(shown);

    expect(screen.queryAllByTestId('status-strip')).toHaveLength(
      [...titled, ...hubs].includes(shown.path) ? 0 : 1,
    );
  });
});

describe('the top bar', () => {
  it.each(screens)('shows on $path only when it holds a title', async (shown) => {
    await open(shown);

    expect(screen.queryAllByRole('banner').map((banner) => banner.textContent)).toEqual(
      titled.includes(shown.path) ? [shown.title] : [],
    );
  });
});

type Router = ReturnType<typeof renderApp>['router'];

const tab = (name: string) => within(screen.getByRole('navigation')).getByRole('link', { name });
const pressedIn = 'duration-(--duration-press-in)';

function answerFor({ handlers = [] }: Shown) {
  server.use(...handlers);
}

async function tapTo(name: string, shown: Shown) {
  answerFor(shown);
  fireEvent.click(tab(name));
  expect(await screen.findByRole('heading', { level: 1, name: shown.title })).toBeVisible();
}

async function follow(link: string, shown: Shown) {
  answerFor(shown);
  fireEvent.click(await screen.findByRole('link', { name: link }));
  expect(await screen.findByRole('heading', { level: 1, name: shown.title })).toBeVisible();
}

const at = ({ state, history }: Router) => ({
  href: state.location.href,
  index: history.location.state.__TSR_index,
  key: history.location.state.__TSR_key,
  length: history.length,
});

const [settings, hidden] = settingsArea as [Shown, Shown];
const [admin, person] = adminArea as [Shown, Shown];
const today: Shown = {
  path: '/',
  title: homeHeadline,
};

describe('a bottom-bar tab tap', () => {
  it.each([
    ['Settings', settings],
    ['Admin', admin],
  ])('goes back to Today from %s when Today came before it', async (name, shown) => {
    const { router, container } = await open(today);
    await tapTo(name, shown);
    const before = at(router);

    await tapTo('Today', today);

    expect(at(router)).toMatchObject({ href: '/', index: before.index - 1, length: 2 });
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('goes back to Today in the browser, with no entry pushed before the back lands', async () => {
    server.use(refreshSucceeds(adminSession));
    const { router } = renderApp('/', { history: browserHistoryAt('/') });
    expect(await screen.findByRole('heading', { level: 1, name: today.title })).toBeVisible();
    await tapTo('Settings', settings);
    const { length } = at(router);

    fireEvent.click(tab('Today'));
    await browserTraversal();

    expect(await screen.findByRole('heading', { level: 1, name: today.title })).toBeVisible();
    expect(at(router)).toMatchObject({ href: '/', index: 0, length });
  });

  it('keeps Today below the other tabs, replacing one with the next', async () => {
    const { router } = await open(today);
    await tapTo('Settings', settings);
    expect(at(router)).toMatchObject({ href: '/settings', index: 1, length: 2 });

    await tapTo('Admin', admin);
    expect(at(router)).toMatchObject({ href: '/admin', index: 1, length: 2 });

    await tapTo('Today', today);
    expect(at(router)).toMatchObject({ href: '/', index: 0, length: 2 });
  });

  it.each([
    ['Today', hidden, today],
    ['Admin', hidden, admin],
    ['Settings', person, settings],
    ['Admin', person, admin],
  ])('to %s from a deep link to %s replaces its entry', async (name, from, to) => {
    const { router } = await open(from);

    await tapTo(name, to);

    expect(at(router)).toMatchObject({ href: to.path, index: 0, length: 1 });
  });

  it('goes back to the screen of the lit tab when it came before', async () => {
    const { router } = await open(settings);
    await follow('Hidden, 0', hidden);

    await tapTo('Settings', settings);

    expect(at(router)).toMatchObject({ href: '/settings', index: 0, length: 2 });
  });

  it.each([today, settings, admin, { ...today, path: '/?earlier=2' }])(
    'changes nothing on the screen of its own tab, $path',
    async (shown) => {
      const { router } = await open(shown);
      const lit = within(screen.getByRole('navigation')).getByRole('link', { current: 'page' });
      const before = at(router);

      fireEvent.click(lit);
      await advance(0);

      expect(at(router)).toEqual(before);
    },
  );

  it('keeps the earlier days of Today when it replaces an entry with Today', async () => {
    const { router } = await open({ ...today, path: '/?earlier=2' });
    await tapTo('Settings', settings);
    await follow('Hidden, 0', hidden);

    await tapTo('Today', today);

    expect(at(router)).toMatchObject({ href: '/?earlier=2', index: 2, length: 3 });
  });

  it('presses in while a touch holds it, and goes there once on release', async () => {
    const { router, container } = await open(today);
    const touch = user();

    await touch.pointer({ keys: '[TouchA>]', target: tab('Settings') });
    expect(tab('Settings')).toHaveClass(pressedIn);

    await touch.pointer({ keys: '[/TouchA]', target: tab('Settings') });
    expect(await screen.findByRole('heading', { level: 1, name: settings.title })).toBeVisible();
    expect(tab('Settings')).not.toHaveClass(pressedIn);
    expect(at(router)).toMatchObject({ href: '/settings', index: 1, length: 2 });
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('goes there once on Enter', async () => {
    const { router } = await open(today);
    tab('Settings').focus();

    await user().keyboard('{Enter}');

    expect(await screen.findByRole('heading', { level: 1, name: settings.title })).toBeVisible();
    expect(at(router)).toMatchObject({ href: '/settings', index: 1, length: 2 });
  });

  it('leaves a click that opens elsewhere to the browser', async () => {
    const { router } = await open(today);
    await tapTo('Settings', settings);
    const before = at(router);

    fireEvent.click(tab('Today'), { ctrlKey: true });
    await advance(0);

    expect(at(router)).toEqual(before);
  });
});

describe('the tab knob', () => {
  it.each([
    { shown: today, tab: 'Today' },
    { shown: settings, tab: 'Settings' },
    { shown: admin, tab: 'Admin' },
  ])('is a third of the bar, under the lit tab, on $shown.path', async ({ shown, tab }) => {
    await open(shown);

    expect(knob()).toHaveStyle({ width: '33.333333333333336%', transform: placeOf[tab] });
  });

  it('is half the bar for a user with two tabs', async () => {
    server.use(refreshSucceeds(miraSession));
    renderApp('/settings');
    expect(await screen.findByRole('heading', { level: 1, name: 'Settings' })).toBeVisible();

    expect(knob()).toHaveStyle({ width: '50%', transform: 'translateX(100%)' });
  });

  it('slides to the tab tapped', async () => {
    await open(settings);

    await tapTo('Admin', admin);

    expect(knob()).toHaveStyle({ transform: 'translateX(200%)' });
  });
});

const point = (x: number, y = 0, pointer: { pointerId?: number; pointerType?: string } = {}) => ({
  clientX: 200 + x,
  clientY: 300 + y,
  pointerId: 1,
  isPrimary: true,
  button: 0,
  ...pointer,
});

function measurePill(width: number) {
  const pill = (knob() as HTMLElement).parentElement as HTMLElement;
  vi.spyOn(pill, 'getBoundingClientRect').mockReturnValue({ width } as DOMRect);
}

async function press(
  from: Element,
  moves: readonly (readonly [number, number?])[],
  every = 1000,
  pointer: { pointerId?: number; pointerType?: string } = {},
) {
  fireEvent.pointerDown(from, point(0, 0, pointer));
  for (const [x, y] of moves) {
    fireEvent.pointerMove(from, point(x, y, pointer));
    await advance(every);
  }
  const [x, y] = moves.at(-1) as readonly [number, number?];
  return async (on: Element = from) => {
    fireEvent.pointerUp(on, point(x, y, pointer));
    await advance(0);
  };
}

describe('a swipe along the tab pill', () => {
  it('pushes the tab it ends on from Today, and the knob settles under it', async () => {
    const { router, container } = await open(today);
    measurePill(240);

    const release = await press(tab('Today'), [[40], [80]]);
    await release();

    expect(knob()).toHaveStyle({ transform: 'translateX(100%)' });
    expect(knob()).not.toHaveAttribute('data-dragging');
    expect(await screen.findByRole('heading', { level: 1, name: settings.title })).toBeVisible();
    expect(at(router)).toMatchObject({ href: '/settings', index: 1, length: 2 });
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('opens nothing on the tabs it passes, only where it is let go', async () => {
    const { router } = await open(today);
    answerFor(admin);
    measurePill(240);
    const before = at(router);

    const release = await press(tab('Today'), [[60], [100], [150]]);

    expect(knob()).toHaveStyle({ transform: 'translateX(187.5%)' });
    expect(knob()).toHaveAttribute('data-dragging', 'true');
    expect(at(router)).toEqual(before);

    await release();

    expect(await screen.findByRole('heading', { level: 1, name: admin.title })).toBeVisible();
    expect(at(router)).toMatchObject({ href: '/admin', index: 1, length: 2 });
  });

  it('goes back to Today when Today came before it', async () => {
    const { router } = await open(today);
    await tapTo('Settings', settings);
    measurePill(240);

    const release = await press(tab('Settings'), [[-40], [-75]]);
    await release();

    expect(knob()).toHaveStyle({ transform: 'translateX(0%)' });
    expect(await screen.findByRole('heading', { level: 1, name: today.title })).toBeVisible();
    expect(at(router)).toMatchObject({ href: '/', index: 0, length: 2 });
  });

  it('goes to Today with its last search from a screen below Settings', async () => {
    const { router } = await open({ ...today, path: '/?earlier=2' });
    await tapTo('Settings', settings);
    await follow('Hidden, 0', hidden);
    measurePill(240);

    const release = await press(tab('Settings'), [[-40], [-80]]);
    await release();

    expect(await screen.findByRole('heading', { level: 1, name: today.title })).toBeVisible();
    expect(at(router)).toMatchObject({ href: '/?earlier=2', index: 2, length: 3 });
  });

  it('lands on the next tab after a flick shorter than half a tab', async () => {
    const { router } = await open(today);
    measurePill(240);

    const release = await press(tab('Today'), [[15], [30]], 16);
    await release();

    expect(await screen.findByRole('heading', { level: 1, name: settings.title })).toBeVisible();
    expect(at(router)).toMatchObject({ href: '/settings', index: 1, length: 2 });
  });

  it('lands on the tab past the finger after a flick, not the one after the start', async () => {
    const { router } = await open(today);
    answerFor(admin);
    measurePill(240);

    const release = await press(tab('Today'), [[60], [110]], 16);
    await release();

    expect(await screen.findByRole('heading', { level: 1, name: admin.title })).toBeVisible();
    expect(at(router)).toMatchObject({ href: '/admin', index: 1, length: 2 });
  });

  it.each([
    { shown: admin, name: 'Admin', x: 15, transform: 'translateX(200%)' },
    { shown: today, name: 'Today', x: -15, transform: 'translateX(0%)' },
  ])(
    'stays on $name after a flick off the end of the pill',
    async ({ shown, name, x, transform }) => {
      const { router } = await open(shown);
      measurePill(240);
      const before = at(router);

      const release = await press(tab(name), [[x], [2 * x]], 16);
      await release();

      expect(knob()).toHaveStyle({ transform });
      expect(at(router)).toEqual(before);
    },
  );

  it('lands on the tab before after a flick back', async () => {
    const { router } = await open(admin);
    measurePill(240);

    const release = await press(tab('Admin'), [[-15], [-30]], 16);
    await release();

    expect(await screen.findByRole('heading', { level: 1, name: settings.title })).toBeVisible();
    expect(at(router)).toMatchObject({ href: '/settings' });
  });

  it('changes nothing when it comes back to the tab it started on, its click included', async () => {
    const { router } = await open(today);
    measurePill(240);
    const before = at(router);

    const release = await press(tab('Today'), [[80], [10]]);
    await release();
    fireEvent.click(tab('Today'), { detail: 1 });
    await advance(0);

    expect(knob()).toHaveStyle({ transform: 'translateX(0%)' });
    expect(at(router)).toEqual(before);
  });

  it('swallows only the one click that follows it', async () => {
    const { router } = await open(today);
    measurePill(240);
    const release = await press(tab('Today'), [[80], [10]]);
    await release();
    fireEvent.click(tab('Today'), { detail: 1 });

    await tapTo('Settings', settings);

    expect(at(router)).toMatchObject({ href: '/settings', index: 1, length: 2 });
  });

  it('leaves the keys alone after a touch swipe that no click followed', async () => {
    const { router } = await open(today);
    measurePill(240);
    const release = await press(tab('Today'), [[80], [10]]);
    await release();
    tab('Settings').focus();

    await user().keyboard('{Enter}');

    expect(await screen.findByRole('heading', { level: 1, name: settings.title })).toBeVisible();
    expect(at(router)).toMatchObject({ href: '/settings', index: 1, length: 2 });
  });

  it('is a tap when the press moves only a few pixels', async () => {
    const { router } = await open(today);
    measurePill(240);

    const release = await press(tab('Settings'), [[6, 3]]);
    await release();
    fireEvent.click(tab('Settings'), { detail: 1 });

    expect(await screen.findByRole('heading', { level: 1, name: settings.title })).toBeVisible();
    expect(at(router)).toMatchObject({ href: '/settings', index: 1, length: 2 });
    expect(knob()).not.toHaveAttribute('data-dragging');
  });

  it.each([
    [5, 40],
    [10, 10],
  ])('leaves a scroll that starts on the pill to the page, first moving %s, %s', async (x, y) => {
    const { router } = await open(today);
    measurePill(240);
    const before = at(router);

    const release = await press(tab('Today'), [
      [x, y],
      [90, 60],
    ]);
    await release();

    expect(knob()).toHaveStyle({ transform: 'translateX(0%)' });
    expect(at(router)).toEqual(before);
  });

  it('takes no press but the primary button', async () => {
    const { router } = await open(today);
    measurePill(240);
    const before = at(router);

    fireEvent.pointerDown(tab('Today'), { ...point(0), button: 2 });
    fireEvent.pointerMove(tab('Today'), point(80));
    fireEvent.pointerUp(tab('Today'), point(80));
    await advance(0);

    expect(knob()).toHaveStyle({ transform: 'translateX(0%)' });
    expect(at(router)).toEqual(before);
  });

  it('puts the knob back with no navigation when the browser takes the touch', async () => {
    const { router } = await open(today);
    measurePill(240);
    const before = at(router);
    await press(tab('Today'), [[80]]);

    fireEvent.pointerCancel(tab('Today'), point(80));
    await advance(0);
    fireEvent.pointerUp(tab('Today'), point(80));
    await advance(0);

    expect(knob()).toHaveStyle({ transform: 'translateX(0%)' });
    expect(knob()).not.toHaveAttribute('data-dragging');
    expect(at(router)).toEqual(before);
  });

  it('stops the knob at the end of the pill and presses nothing it is let go over', async () => {
    const { router } = await open(settings);
    await follow('Hidden, 0', hidden);
    answerFor(admin);
    measurePill(240);

    const release = await press(tab('Settings'), [[60], [400]]);
    expect(knob()).toHaveStyle({ transform: 'translateX(200%)' });
    await release(screen.getByRole('button', { name: 'Back' }));

    expect(await screen.findByRole('heading', { level: 1, name: admin.title })).toBeVisible();
    expect(at(router)).toMatchObject({ href: '/admin', index: 1, length: 2 });
  });

  it('works between two tabs', async () => {
    server.use(refreshSucceeds(miraSession));
    const { router } = renderApp('/settings');
    expect(await screen.findByRole('heading', { level: 1, name: 'Settings' })).toBeVisible();
    measurePill(160);

    const release = await press(tab('Settings'), [[-40], [-60]]);
    expect(knob()).toHaveStyle({ width: '50%', transform: 'translateX(25%)' });
    await release();

    expect(await screen.findByRole('heading', { level: 1, name: today.title })).toBeVisible();
    expect(at(router)).toMatchObject({ href: '/', index: 0, length: 1 });
  });
});

describe('a swipe that comes back to its tab', () => {
  it('opens nothing when the touch press it leaves behind clicks the tab', async () => {
    const { router } = await open(settings);
    await follow('Hidden, 0', hidden);
    measurePill(240);
    const before = at(router);

    const release = await press(tab('Settings'), [[80], [5]], 1000, { pointerType: 'touch' });
    await release();
    await advance(100);

    expect(at(router)).toEqual(before);
    expect(tab('Settings')).not.toHaveClass(pressedIn);
  });

  it('opens nothing when the mouse clicks the tab after it', async () => {
    const { router } = await open(settings);
    await follow('Hidden, 0', hidden);
    measurePill(240);
    const before = at(router);

    const release = await press(tab('Settings'), [[80], [5]]);
    await release();
    fireEvent.click(tab('Settings'), { detail: 1 });
    await advance(100);

    expect(at(router)).toEqual(before);
  });
});

describe('the tab pill', () => {
  it('shows an icon and no text on each tab', async () => {
    await open(today);

    const tabs = within(screen.getByRole('navigation')).getAllByRole('link');
    expect(tabs.map((link) => link.getAttribute('aria-label'))).toEqual([
      'Today',
      'Settings',
      'Admin',
    ]);
    for (const link of tabs) {
      expect(link).toHaveTextContent(/^$/);
      expect(link.querySelector('svg')).toBeVisible();
    }
  });

  it('starts no dragging of the tab links', async () => {
    await open(today);

    expect(fireEvent.dragStart(tab('Settings'))).toBe(false);
  });

  it('follows only the finger that pressed', async () => {
    const { router } = await open(today);
    measurePill(240);
    const before = at(router);

    fireEvent.pointerDown(tab('Today'), point(0));
    fireEvent.pointerMove(tab('Today'), point(80, 0, { pointerId: 2 }));
    fireEvent.pointerUp(tab('Today'), point(80, 0, { pointerId: 2 }));
    await advance(0);

    expect(knob()).not.toHaveAttribute('data-dragging');
    fireEvent.pointerCancel(tab('Today'), point(80, 0, { pointerId: 2 }));
    expect(at(router)).toEqual(before);
    fireEvent.pointerUp(tab('Today'), point(0));
  });

  it('drops a swipe when another press starts', async () => {
    const { router } = await open(today);
    measurePill(240);
    const before = at(router);
    await press(tab('Today'), [[40], [80]]);

    fireEvent.pointerDown(tab('Settings'), point(80, 0, { pointerId: 2 }));
    expect(knob()).toHaveStyle({ transform: 'translateX(0%)' });
    expect(knob()).not.toHaveAttribute('data-dragging');
    fireEvent.pointerUp(tab('Today'), point(80));
    await advance(0);

    expect(at(router)).toEqual(before);
    fireEvent.pointerUp(tab('Settings'), point(80, 0, { pointerId: 2 }));
  });

  it('drops a swipe when the screen changes under it', async () => {
    const { router } = await open(today);
    answerFor(admin);
    measurePill(240);
    const release = await press(tab('Today'), [[40], [80]]);

    await act(() => router.navigate({ to: '/admin' }));
    expect(await screen.findByRole('heading', { level: 1, name: admin.title })).toBeVisible();
    const before = at(router);
    expect(knob()).toHaveStyle({ transform: 'translateX(200%)' });
    await release();

    expect(at(router)).toEqual(before);
  });

  it('drops a swipe when the bar goes', async () => {
    const { router, unmount } = await open(today);
    measurePill(240);
    const release = await press(tab('Today'), [[40], [80]]);
    const before = at(router);
    unmount();
    await release(document.body);

    expect(at(router)).toEqual(before);
  });

  it('lets a tap through after a touch swipe that no click followed', async () => {
    const { router } = await open(today);
    measurePill(240);
    const release = await press(tab('Today'), [[40], [80]], 1000, { pointerType: 'touch' });
    await release();
    expect(await screen.findByRole('heading', { level: 1, name: settings.title })).toBeVisible();

    fireEvent.pointerDown(tab('Admin'), point(0));
    fireEvent.pointerUp(tab('Admin'), point(0));
    await tapTo('Admin', admin);

    expect(at(router)).toMatchObject({ href: '/admin', index: 1, length: 2 });
  });

  it('stops following the pointer once let go', async () => {
    await open(today);
    measurePill(240);
    const release = await press(tab('Today'), [[80], [5]]);
    await release();

    fireEvent.pointerMove(tab('Today'), point(80));
    await advance(0);

    expect(knob()).toHaveStyle({ transform: 'translateX(0%)' });
    expect(knob()).not.toHaveAttribute('data-dragging');
  });

  it('holds the knob under the tab let go on while the browser goes back', async () => {
    server.use(refreshSucceeds(adminSession));
    const { router } = renderApp('/', { history: browserHistoryAt('/') });
    expect(await screen.findByRole('heading', { level: 1, name: today.title })).toBeVisible();
    await tapTo('Settings', settings);
    measurePill(240);

    const release = await press(tab('Settings'), [[-40], [-80]]);
    await release();

    expect(knob()).toHaveStyle({ transform: 'translateX(0%)' });
    expect(knob()).not.toHaveAttribute('data-dragging');
    await browserTraversal();
    expect(await screen.findByRole('heading', { level: 1, name: today.title })).toBeVisible();
    expect(at(router)).toMatchObject({ href: '/', index: 0 });
  });
});
