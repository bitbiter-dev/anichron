import { act, screen, within } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { beforeEach, describe, expect, it } from 'vitest';
import type { AdminUser } from '../../../api/users';
import { axeResults } from '../../../test/axe';
import {
  adminSession,
  miraSession,
  problemResponse,
  refreshSucceeds,
} from '../../../test/handlers/auth';
import { adminUser, usersAnswer, viewingAdmin } from '../../../test/handlers/users';
import { renderApp } from '../../../test/render-app';
import { server } from '../../../test/server';
import { advance, user } from '../../../test/time';

beforeEach(() => {
  server.use(refreshSucceeds(adminSession));
});

const rows = async () =>
  within(await screen.findByRole('list', { name: 'Users' })).getAllByRole('listitem');

describe('the users list', () => {
  it("shows each user's name, email, badges and storage configs, in the server's order", async () => {
    server.use(
      usersAnswer(() => [
        viewingAdmin,
        adminUser({ id: 'b', username: 'bo', email: 'bo@example.com', isAdmin: true }),
        adminUser({
          id: 'c',
          username: 'cleo',
          email: 'cleo@example.com',
          isDisabled: true,
          storageConfigCount: 2,
        }),
        adminUser({ id: 'm', username: 'mira', email: 'mira@example.com' }),
      ]),
    );
    const { container } = renderApp('/admin/users');

    expect((await rows()).map((row) => row.textContent)).toEqual([
      'aliceYouAdminalice@example.comNo storage config',
      'boAdminbo@example.com1 storage config',
      'cleoDisabledcleo@example.com2 storage configs',
      'miramira@example.com1 storage config',
    ]);
    expect(screen.getByRole('banner')).toHaveTextContent('Users');
    expect(
      within(screen.getByRole('list', { name: 'Users' }))
        .getAllByRole('link')
        .map((link) => link.getAttribute('href')),
    ).toEqual([
      `/admin/users/${viewingAdmin.id}`,
      '/admin/users/b',
      '/admin/users/c',
      '/admin/users/m',
    ]);
    expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'false');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it("asks for the users with the session's token", async () => {
    const tokens: (string | null)[] = [];
    server.use(
      usersAnswer(
        () => [viewingAdmin],
        (token) => tokens.push(token),
      ),
    );
    renderApp('/admin/users');

    expect(await rows()).toHaveLength(1);
    expect(tokens).toEqual([`Bearer ${adminSession.accessToken}`]);
  });

  it('marks only the viewer as You, even beside another admin', async () => {
    server.use(
      usersAnswer(() => [
        adminUser({ id: 'b', username: 'bo', email: 'bo@example.com', isAdmin: true }),
        viewingAdmin,
      ]),
    );
    renderApp('/admin/users');

    const [other, viewer] = await rows();
    expect(within(other as HTMLElement).queryByText('You')).toBeNull();
    expect(within(viewer as HTMLElement).getByText('You')).toBeVisible();
  });

  it('is busy while the list loads', async () => {
    const answers: ((users: AdminUser[]) => void)[] = [];
    server.use(usersAnswer(() => new Promise((resolve) => answers.push(resolve))));
    renderApp('/admin/users');
    await screen.findByRole('main');
    for (let step = 0; answers.length === 0; step++) {
      if (step === 100) throw new Error('the users were never asked for.');
      await advance(1);
    }

    expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'true');
    act(() => {
      answers[0]?.([viewingAdmin]);
    });
    expect(await rows()).toHaveLength(1);
    expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'false');
  });

  it('offers Try again when the list cannot load', async () => {
    let fails = true;
    server.use(
      usersAnswer(() =>
        fails ? HttpResponse.json({ status: 500 }, { status: 500 }) : [viewingAdmin],
      ),
    );
    const { container } = renderApp('/admin/users');
    await advance(10_000);

    expect(await screen.findByText("Couldn't load the users.")).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
    fails = false;
    await user().click(screen.getByRole('button', { name: 'Try again' }));
    expect(await rows()).toHaveLength(1);
    expect(screen.queryByText("Couldn't load the users.")).toBeNull();
  });

  it('says so when the server cannot be reached', async () => {
    server.use(usersAnswer(() => problemResponse(503, 'service_unavailable')));
    renderApp('/admin/users');
    await advance(10_000);

    expect(await screen.findByText("Can't reach Anichron. Check your connection.")).toBeVisible();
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
    renderApp('/admin/users');

    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeVisible();
    expect(asked).toBe(0);
  });
});
