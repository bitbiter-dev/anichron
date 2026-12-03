import { act, fireEvent, screen, within } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { beforeEach, describe, expect, it } from 'vitest';
import type { AdminUserDetail } from '../../api/users';
import { axeResults } from '../../test/axe';
import {
  adminSession,
  miraSession,
  problemResponse,
  refreshSucceeds,
} from '../../test/handlers/auth';
import { everyoneHasMemories } from '../../test/handlers/flashbacks';
import {
  adminUser,
  userAnswer,
  userDetail,
  usersAnswer,
  viewingAdmin,
} from '../../test/handlers/users';
import { renderApp } from '../../test/render-app';
import { server } from '../../test/server';
import { advance, user } from '../../test/time';

const cleo = userDetail({
  id: '0199a1b2-c3d4-7e5f-8a9b-00000000000c',
  username: 'cleo',
  email: 'cleo@example.com',
  storageConfigCount: 2,
  assetCount: 12_345,
});

const notFound = { name: 'Page not found' } as const;

beforeEach(() => {
  server.use(refreshSucceeds(adminSession));
});

const banner = () => within(screen.getByRole('banner'));

async function titled(name: string) {
  const heading = await screen.findByRole('heading', { level: 1, name });
  expect(screen.getByRole('banner')).toContainElement(heading);
}

function details() {
  return within(screen.getByRole('main'))
    .getAllByRole('term')
    .map((term) => [term.textContent, term.nextElementSibling?.textContent]);
}

function only(detail: AdminUserDetail) {
  return userAnswer((id) =>
    id === detail.id ? detail : HttpResponse.json({ status: 404 }, { status: 404 }),
  );
}

describe("a user's detail screen", () => {
  it("shows the user's name as its title, and their username, email, storage and photos and videos", async () => {
    server.use(only(cleo));
    const { container } = renderApp(`/admin/users/${cleo.id}`);

    await titled('cleo');
    expect(details()).toEqual([
      ['Username', 'cleo'],
      ['Email', 'cleo@example.com'],
      ['Storage', '2 storage configs'],
      ['Photos and videos', '12,345'],
    ]);
    expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'false');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it("asks for the user with the session's token", async () => {
    const tokens: (string | null)[] = [];
    server.use(
      userAnswer(
        () => cleo,
        (token) => tokens.push(token),
      ),
    );
    renderApp(`/admin/users/${cleo.id}`);

    await titled('cleo');
    expect(tokens).toEqual([`Bearer ${adminSession.accessToken}`]);
  });

  it('says No storage config, and counts nothing as 0', async () => {
    const empty = userDetail({ storageConfigCount: 0, assetCount: 0 });
    server.use(only(empty));
    renderApp(`/admin/users/${empty.id}`);

    await titled('mira');
    expect(details().slice(2)).toEqual([
      ['Storage', 'No storage config'],
      ['Photos and videos', '0'],
    ]);
  });

  it('opens from its row in the users list, and Back returns to the list', async () => {
    server.use(
      usersAnswer(() => [viewingAdmin, adminUser({ ...cleo })]),
      only(cleo),
    );
    const { router } = renderApp('/admin/users');
    const list = await screen.findByRole('list', { name: 'Users' });

    fireEvent.click(within(list).getByRole('link', { name: /^cleo/ }));

    await titled('cleo');
    expect(router.state.location.pathname).toBe(`/admin/users/${cleo.id}`);

    fireEvent.click(banner().getByRole('button', { name: 'Back' }));

    expect(await screen.findByRole('list', { name: 'Users' })).toBeVisible();
    expect(router.state.location.pathname).toBe('/admin/users');
  });

  it("opens the viewer's own detail screen from their row", async () => {
    const own = userDetail({ ...viewingAdmin, assetCount: 3 });
    server.use(
      usersAnswer(() => [viewingAdmin]),
      only(own),
    );
    const { router } = renderApp('/admin/users');
    const list = await screen.findByRole('list', { name: 'Users' });

    fireEvent.click(within(list).getByRole('link', { name: /^alice/ }));

    await titled('alice');
    expect(router.state.location.pathname).toBe(`/admin/users/${viewingAdmin.id}`);
    expect(details()).toContainEqual(['Photos and videos', '3']);
  });

  it('returns to the users list from Back when it was opened directly', async () => {
    server.use(
      only(cleo),
      usersAnswer(() => [viewingAdmin]),
    );
    const { router } = renderApp(`/admin/users/${cleo.id}`);
    await titled('cleo');

    fireEvent.click(banner().getByRole('button', { name: 'Back' }));

    expect(await screen.findByRole('list', { name: 'Users' })).toBeVisible();
    expect(router.state.location.pathname).toBe('/admin/users');
  });

  it('is titled User and busy while the user loads', async () => {
    const answers: ((user: AdminUserDetail) => void)[] = [];
    server.use(userAnswer(() => new Promise((resolve) => answers.push(resolve))));
    const { container } = renderApp(`/admin/users/${cleo.id}`);
    await screen.findByRole('main');
    for (let step = 0; answers.length === 0; step++) {
      if (step === 100) throw new Error('the user was never asked for.');
      await advance(0);
    }

    expect(banner().getByRole('heading', { level: 1, name: 'User' })).toBeVisible();
    expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'true');
    expect(await axeResults(container)).toHaveNoViolations();
    act(() => {
      answers[0]?.(cleo);
    });
    await titled('cleo');
    expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'false');
  });

  it('offers Try again when the user cannot load', async () => {
    let fails = true;
    server.use(
      userAnswer(() => (fails ? HttpResponse.json({ status: 500 }, { status: 500 }) : cleo)),
    );
    const { container } = renderApp(`/admin/users/${cleo.id}`);
    await advance(10_000);

    expect(await screen.findByText("Couldn't load the user.")).toBeVisible();
    expect(banner().getByRole('heading', { level: 1, name: 'User' })).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
    fails = false;
    await user().click(screen.getByRole('button', { name: 'Try again' }));
    await titled('cleo');
    expect(screen.queryByText("Couldn't load the user.")).toBeNull();
  });

  it('says so when the server cannot be reached', async () => {
    server.use(userAnswer(() => problemResponse(503, 'service_unavailable')));
    renderApp(`/admin/users/${cleo.id}`);
    await advance(10_000);

    expect(await screen.findByText("Can't reach Anichron. Check your connection.")).toBeVisible();
  });

  it("shows the app's not-found page for an unknown user, and leaves it for Home", async () => {
    server.use(only(cleo), everyoneHasMemories());
    const { container, router } = renderApp('/admin/users/0199a1b2-c3d4-7e5f-8a9b-0000000000ff');

    expect(await screen.findByRole('heading', notFound)).toBeVisible();
    expect(screen.queryByRole('banner')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();

    fireEvent.click(screen.getByRole('link', { name: 'Go to On This Day' }));

    expect(await screen.findByRole('heading', { level: 1, name: 'On This Day' })).toBeVisible();
    expect(router.state.location.pathname).toBe('/');
  });

  it('is not found for a user who is not an admin, and asks the server nothing', async () => {
    let asked = 0;
    server.use(
      refreshSucceeds(miraSession),
      userAnswer(
        () => cleo,
        () => asked++,
      ),
    );
    renderApp(`/admin/users/${cleo.id}`);

    expect(await screen.findByRole('heading', notFound)).toBeVisible();
    expect(asked).toBe(0);
  });
});
