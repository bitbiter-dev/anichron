import { act, fireEvent, screen, within } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { beforeEach, describe, expect, it } from 'vitest';
import type { StorageConfig } from '../../../api/admin/storage-configs';
import type { AdminUser } from '../../../api/admin/users';
import { axeResults } from '../../../test/axe';
import { motions } from '../../../test/reduced-motion';
import {
  adminSession,
  miraSession,
  problemResponse,
  refreshSucceeds,
} from '../../../test/handlers/auth';
import { everyoneHasMemories } from '../../../test/handlers/flashbacks';
import { storageConfig, storageConfigsAnswers } from '../../../test/handlers/storage-configs';
import {
  adminUser,
  userAnswer,
  userDetail,
  usersAnswer,
  viewingAdmin,
} from '../../../test/handlers/users';
import {
  worker,
  workersAnswers,
  workItemCounts,
  workItemEvents,
  workItemPages,
  workSchedulesAnswers,
} from '../../../test/handlers/work-items';
import { homeHeading } from '../../../test/home';
import { renderApp } from '../../../test/render-app';
import { server } from '../../../test/server';
import { advance, user } from '../../../test/time';

const admin = { level: 1, name: 'Admin' } as const;
const bar = () => within(screen.getByRole('navigation'));
const region = (name: string) => within(screen.getByRole('region', { name }));
const totalOf = (name: string) =>
  screen.getByRole('region', { name }).querySelector('h2')?.parentElement?.lastElementChild
    ?.textContent;
const people = () => within(screen.getByRole('list', { name: 'People' })).getAllByRole('link');

function expectPeople(names: string[]) {
  expect(people()).toHaveLength(names.length);
  people().forEach((link, at) => {
    expect(link).toHaveAccessibleName(names[at]);
  });
}

const bo = adminUser({ id: 'b', username: 'bo', email: 'bo@example.com', isAdmin: true });
const cleo = adminUser({ id: 'c', username: 'cleo', email: 'c@example.com', isDisabled: true });
const mira = adminUser({ id: 'm', username: 'mira', email: 'mira@example.com' });

const owned = (owner: AdminUser, n: number, overrides: Partial<StorageConfig> = {}) =>
  storageConfig(
    `${owner.id}-${String(n)}`,
    owner.username,
    `/data/originals/${owner.username}/${String(n)}`,
    {
      ownerId: owner.id,
      ...overrides,
    },
  );

function serve(users: AdminUser[], configs: StorageConfig[] = []) {
  server.use(
    usersAnswer(() => users),
    storageConfigsAnswers(configs),
  );
}

async function openHub() {
  const rendered = renderApp('/admin');
  expect(await screen.findByRole('heading', admin)).toBeInTheDocument();
  await screen.findByRole('region', { name: 'People' });
  await advance(0);
  return rendered;
}

beforeEach(() => {
  server.use(refreshSucceeds(adminSession), workersAnswers([]));
});

describe('the admin area', () => {
  it('is a bottom-bar item of its own for an admin, after Today and Settings', async () => {
    server.use(everyoneHasMemories());
    const { container } = renderApp('/');
    expect(await screen.findByRole('heading', homeHeading)).toBeVisible();

    expect(
      bar()
        .getAllByRole('link')
        .map((link) => link.getAttribute('aria-label')),
    ).toEqual(['Today', 'Settings', 'Admin']);
    expect(bar().getByRole('link', { name: 'Admin' })).toHaveAttribute('href', '/admin');
    expect(bar().getByRole('link', { name: 'Admin' })).not.toHaveAttribute('aria-current');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('is not in the bottom bar of a user who is not an admin', async () => {
    server.use(refreshSucceeds(miraSession), everyoneHasMemories());
    renderApp('/');
    expect(await screen.findByRole('heading', homeHeading)).toBeVisible();

    expect(
      bar()
        .getAllByRole('link')
        .map((link) => link.getAttribute('aria-label')),
    ).toEqual(['Today', 'Settings']);
  });

  it('is not found for a user who is not an admin, and asks the server nothing', async () => {
    let asked = 0;
    server.use(
      refreshSucceeds(miraSession),
      usersAnswer(
        () => [viewingAdmin],
        () => asked++,
      ),
    );
    const { router } = renderApp('/admin');

    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeVisible();
    expect(asked).toBe(0);
    await act(() => router.navigate({ to: '/settings' }));
    expect(await screen.findByRole('button', { name: 'Account' })).toBeVisible();
    expect(screen.queryByRole('link', { name: 'Admin' })).toBeNull();
  });
});

describe('the hub', () => {
  it("opens with the library's size, then Workers, then People, with no top bar or return button", async () => {
    serve(
      [viewingAdmin, mira],
      [owned(mira, 1, { assetCount: 1200 }), owned(mira, 2, { assetCount: 34 })],
    );
    const { container, router } = await openHub();

    expect(router.state.location.pathname).toBe('/admin');
    expect(screen.getByRole('main')).toHaveTextContent(/^Admin1,234 photos and videosWorkers/);
    expect(
      screen.getAllByRole('heading', { level: 2 }).map((heading) => heading.textContent),
    ).toEqual(['Workers', 'People']);
    expect(screen.queryByRole('banner')).toBeNull();
    expect(bar().queryByRole('button', { name: 'Back' })).toBeNull();
    expect(bar().getByRole('link', { name: 'Admin' })).toHaveAttribute('aria-current', 'page');
    expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'false');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('says the library is empty while nobody has a photo or video', async () => {
    serve([viewingAdmin]);
    await openHub();

    expect(screen.getByText('An empty library')).toBeVisible();
  });

  it.each(motions)(
    'is busy, shaped like its bands, while the people load, and settles under %s',
    async (_, motion) => {
      motion();
      const answers: ((users: AdminUser[]) => void)[] = [];
      server.use(
        usersAnswer(() => new Promise((resolve) => answers.push(resolve))),
        storageConfigsAnswers([]),
      );
      renderApp('/admin');
      await screen.findByRole('heading', admin);
      for (let step = 0; answers.length === 0; step++) {
        if (step === 100) throw new Error('the users were never asked for.');
        await advance(1);
      }

      expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'true');
      expect(screen.getByRole('main').querySelector('.skeleton')).not.toBeNull();
      expect(screen.queryByRole('region', { name: 'People' })).toBeNull();
      act(() => {
        answers[0]?.([viewingAdmin]);
      });
      expect(await screen.findByRole('region', { name: 'People' })).toBeVisible();
      expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'false');
      expect(screen.getByRole('main').querySelector('.skeleton')).toBeNull();
      expect(await axeResults(document.body)).toHaveNoViolations();
    },
  );

  it('offers Try again when the people cannot load', async () => {
    let fails = true;
    server.use(
      usersAnswer(() =>
        fails ? HttpResponse.json({ status: 500 }, { status: 500 }) : [viewingAdmin],
      ),
      storageConfigsAnswers([]),
    );
    const { container } = renderApp('/admin');
    await advance(10_000);

    expect(await screen.findByText("Couldn't load the users.")).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
    fails = false;
    await user().click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('region', { name: 'People' })).toBeVisible();
    expect(screen.queryByText("Couldn't load the users.")).toBeNull();
  });

  it('keeps the loaded people when a later read fails', async () => {
    let fails = false;
    server.use(
      usersAnswer(() =>
        fails ? problemResponse(503, 'service_unavailable') : [viewingAdmin, mira],
      ),
      storageConfigsAnswers(() =>
        fails ? problemResponse(503, 'service_unavailable') : [owned(mira, 1, { assetCount: 3 })],
      ),
    );
    const { router } = await openHub();
    fails = true;
    act(() => {
      void router.options.context.queryClient.invalidateQueries();
    });
    await advance(10_000);

    expectPeople(['alice, You, Admin, No photos or videos', 'mira, 3 photos and videos']);
    expect(screen.queryByRole('button', { name: 'Try again' })).toBeNull();
  });

  it('says it could not load the storage configs', async () => {
    server.use(
      usersAnswer(() => [viewingAdmin]),
      storageConfigsAnswers(() => problemResponse(500, 'internal')),
    );
    renderApp('/admin');
    await advance(10_000);

    expect(await screen.findByText("Couldn't load the storage configs.")).toBeVisible();
  });

  it('says so when the server cannot be reached', async () => {
    server.use(
      usersAnswer(() => problemResponse(503, 'service_unavailable')),
      storageConfigsAnswers([]),
    );
    renderApp('/admin');
    await advance(10_000);

    expect(await screen.findByText("Can't reach Anichron. Check your connection.")).toBeVisible();
  });
});

describe("the hub's Workers", () => {
  it('counts the Workers by state, only offline in red, and the whole in the heading', async () => {
    serve([viewingAdmin]);
    server.use(
      workersAnswers([
        worker('a@worker', { running: false }),
        worker('b@worker', { current: { id: 'i', kind: 'Crawl', ownerName: 'mira' } }),
        worker('c@worker'),
        worker('d@worker'),
      ]),
    );
    await openHub();

    const summary = region('Workers').getByRole('link');
    expect(summary).toHaveAccessibleName('Work queue, 1 working, 2 idle, 1 offline');
    expect(summary).toHaveAttribute('href', '/admin/work-items');
    expect(region('Workers').getByText('1 offline')).toHaveClass('text-danger');
    expect(region('Workers').getByText('2 idle')).not.toHaveClass('text-danger');
    expect(region('Workers').getByText('1 working')).not.toHaveClass('text-danger');
    expect(totalOf('Workers')).toBe('4 Workers');
  });

  it('counts only the states some Worker is in', async () => {
    serve([viewingAdmin]);
    server.use(workersAnswers([worker('c@worker')]));
    await openHub();

    expect(region('Workers').getByRole('link')).toHaveAccessibleName('Work queue, 1 idle');
    expect(totalOf('Workers')).toBe('1 Worker');
  });

  it('says so when no Worker has reported yet', async () => {
    serve([viewingAdmin]);
    await openHub();

    expect(region('Workers').getByRole('link')).toHaveAccessibleName('Work queue');
    expect(region('Workers').getByText('No Worker has reported yet.')).toBeVisible();
  });

  it('warns while the proxy disk is short of space, with the lowest free space', async () => {
    serve([viewingAdmin]);
    server.use(
      workersAnswers([
        worker('a@worker', { shortOfSpaceFreeBytes: 3_000_000_000 }),
        worker('b@worker', { shortOfSpaceFreeBytes: 2_500_000_000 }),
        worker('c@worker'),
      ]),
    );
    const { container } = await openHub();

    const warning = region('Workers').getByText(
      "Proxy disk almost full: 2.5 GB free. New photos and videos wait until there's more space.",
    );
    expect(warning).toBeVisible();
    expect(warning).toHaveClass('text-danger');
    expect(region('Workers').getByRole('link')).toHaveAccessibleName('Work queue, 3 idle');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('drops the warning once the proxy disk has space again', async () => {
    let workers = [worker('a@worker', { shortOfSpaceFreeBytes: 3_000_000_000 })];
    serve([viewingAdmin]);
    server.use(workersAnswers(() => workers));
    await openHub();
    expect(region('Workers').getByText(/^Proxy disk almost full/)).toBeVisible();

    workers = [worker('a@worker')];
    await advance(15_100);

    expect(screen.queryByText(/proxy disk/i)).toBeNull();
    expect(region('Workers').getByText('1 idle')).toBeVisible();
  });

  it('says nothing about the proxy disk while there is enough space', async () => {
    serve([viewingAdmin]);
    server.use(workersAnswers([worker('a@worker'), worker('b@worker')]));
    await openHub();

    expect(region('Workers').getByText('2 idle')).toBeVisible();
    expect(screen.queryByText(/proxy disk/i)).toBeNull();
  });

  it('says it could not load the Workers', async () => {
    serve([viewingAdmin]);
    server.use(workersAnswers(() => problemResponse(500, 'internal')));
    await openHub();
    await advance(7_100);

    expect(region('Workers').getByText("Couldn't load the Workers.")).toBeVisible();
    expect(region('Workers').getByRole('link')).toHaveAccessibleName('Work queue');
  });

  it('opens the Work queue, which comes back to the hub', async () => {
    serve([viewingAdmin]);
    const { router } = await openHub();
    server.use(
      workItemEvents().handler,
      workItemPages(() => ({})),
      workItemCounts({ active: 0, finished: 0 }),
      workSchedulesAnswers([]),
    );

    fireEvent.click(region('Workers').getByRole('link'));
    expect(await screen.findByRole('heading', { level: 1, name: 'Work queue' })).toBeVisible();
    fireEvent.click(bar().getByRole('button', { name: 'Back' }));

    expect(await screen.findByRole('heading', admin)).toBeInTheDocument();
    expect(router.history.canGoBack()).toBe(false);
  });
});

describe("the hub's People", () => {
  it('names each person with their marks and their share of the library, in the server order', async () => {
    serve(
      [viewingAdmin, bo, cleo, mira],
      [
        owned(bo, 1, { assetCount: 1 }),
        owned(cleo, 1, { assetCount: 3 }),
        owned(mira, 1, { assetCount: 12_000 }),
      ],
    );
    const { container } = await openHub();

    expectPeople([
      'alice, You, Admin, No photos or videos',
      'bo, Admin, 1 photo or video',
      'cleo, Disabled, 3 photos and videos',
      'mira, 12,000 photos and videos',
    ]);
    expect(
      within(screen.getByRole('list', { name: 'People' }))
        .getAllByRole('link')
        .map((link) => link.getAttribute('href')),
    ).toEqual([
      `/admin/users/${viewingAdmin.id}`,
      '/admin/users/b',
      '/admin/users/c',
      '/admin/users/m',
    ]);
    expect(totalOf('People')).toBe('4 people');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('draws each share as one bar of the library, a disabled person in grey', async () => {
    serve(
      [viewingAdmin, cleo, mira],
      [owned(cleo, 1, { assetCount: 1 }), owned(mira, 1, { assetCount: 3 })],
    );
    await openHub();

    const barOf = (name: string) =>
      screen
        .getByRole('link', { name: new RegExp(`^${name}`) })
        .querySelector('[style]') as HTMLElement;
    expect(barOf('alice').style.width).toBe('0%');
    expect(barOf('cleo').style.width).toBe('25%');
    expect(barOf('cleo')).toHaveClass('bg-fg-muted');
    expect(barOf('mira').style.width).toBe('75%');
    expect(barOf('mira')).toHaveClass('bg-accent');
  });

  it('marks a person whose folders are not crawled in red instead of their count', async () => {
    serve(
      [mira, bo],
      [
        owned(mira, 1, { served: false, assetCount: 5 }),
        owned(mira, 2, { served: false }),
        owned(mira, 3, { served: false, isDisabled: true }),
        owned(bo, 1, { isDisabled: true, served: false }),
      ],
    );
    await openHub();

    expectPeople(['mira, 2 not crawled', 'bo, Admin, No photos or videos']);
    expect(screen.getByText('2 not crawled')).toHaveClass('text-danger');
    const boTally = within(screen.getByRole('link', { name: /^bo/ })).getByText('0');
    expect(boTally).not.toHaveClass('text-danger');
  });

  it('shows six people, then all of them with Show all, and six again with Show fewer', async () => {
    const many = ['ada', 'ben', 'cy', 'dee', 'eli', 'fay', 'gus', 'hal'].map((name) =>
      adminUser({ id: name, username: name, email: `${name}@example.com` }),
    );
    serve(many);
    const { container } = await openHub();

    expect(people()).toHaveLength(6);
    expect(totalOf('People')).toBe('8 people');
    const toggle = region('People').getByRole('button', { name: 'Show all' });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');

    await user().click(toggle);

    expect(people()).toHaveLength(8);
    expect(toggle).toHaveTextContent('Show fewer');
    expect(toggle).toHaveAttribute('aria-expanded', 'true');
    expect(toggle).toHaveFocus();
    expect(await axeResults(container)).toHaveNoViolations();

    await user().click(toggle);

    expect(people()).toHaveLength(6);
  });

  it('offers Add a person beside the fold, even for a short list', async () => {
    serve([viewingAdmin]);
    const { router } = await openHub();

    expect(region('People').queryByRole('button', { name: 'Show all' })).toBeNull();
    fireEvent.click(region('People').getByRole('link', { name: 'Add a person' }));

    expect(await screen.findByRole('heading', { level: 1, name: 'New user' })).toBeVisible();
    expect(router.state.location.pathname).toBe('/admin/users/new');
  });

  it("opens a person's screen", async () => {
    serve([viewingAdmin, mira]);
    server.use(userAnswer(() => userDetail(mira)));
    const { router } = await openHub();

    fireEvent.click(screen.getByRole('link', { name: /^mira/ }));

    expect(await screen.findByRole('heading', { level: 1, name: 'mira' })).toBeVisible();
    expect(router.state.location.pathname).toBe('/admin/users/m');
  });

  it("asks for the people with the session's token", async () => {
    const tokens: (string | null)[] = [];
    server.use(
      usersAnswer(
        () => [viewingAdmin],
        (token) => tokens.push(token),
      ),
      storageConfigsAnswers([]),
    );
    await openHub();

    expect(tokens).toEqual([`Bearer ${adminSession.accessToken}`]);
  });
});
