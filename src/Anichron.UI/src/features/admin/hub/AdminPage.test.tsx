import { act, fireEvent, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { axeResults } from '../../../test/axe';
import { adminSession, miraSession, refreshSucceeds } from '../../../test/handlers/auth';
import { everyoneHasMemories } from '../../../test/handlers/flashbacks';
import { usersAnswer, viewingAdmin } from '../../../test/handlers/users';
import { renderApp } from '../../../test/render-app';
import { server } from '../../../test/server';
import { homeHeading } from '../../../test/home';

const home = homeHeading;
const admin = { level: 1, name: 'Admin' } as const;
const bar = () => within(screen.getByRole('navigation'));

async function openHome(session = adminSession) {
  server.use(refreshSucceeds(session), everyoneHasMemories());
  const rendered = renderApp('/');
  expect(await screen.findByRole('heading', home)).toBeVisible();
  return rendered;
}

describe('the admin area', () => {
  it('is a bottom-bar item of its own for an admin, after Today and Settings', async () => {
    const { container } = await openHome();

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
    await openHome(miraSession);

    expect(
      bar()
        .getAllByRole('link')
        .map((link) => link.getAttribute('aria-label')),
    ).toEqual(['Today', 'Settings']);
  });

  it('opens on a landing with a row per admin screen and a back control to Home', async () => {
    const { container, router } = await openHome();

    fireEvent.click(bar().getByRole('link', { name: 'Admin' }));

    expect(await screen.findByRole('heading', admin)).toBeVisible();
    expect(router.state.location.pathname).toBe('/admin');
    expect(bar().getByRole('link', { name: 'Admin' })).toHaveAttribute('aria-current', 'page');
    const rows = within(screen.getByRole('main')).getAllByRole('link');
    expect(rows.map((row) => [row.textContent, row.getAttribute('href')])).toEqual([
      ['Users', '/admin/users'],
      ['Storage', '/admin/storage'],
      ['Work queue', '/admin/work-items'],
    ]);
    for (const row of rows) expect(row.querySelector('svg')).toHaveAttribute('aria-hidden', 'true');
    expect(await axeResults(container)).toHaveNoViolations();

    fireEvent.click(within(screen.getByRole('navigation')).getByRole('button', { name: 'Back' }));

    expect(await screen.findByRole('heading', home)).toBeVisible();
    expect(router.state.location.pathname).toBe('/');
  });

  it('replaces itself with Home when it was opened directly', async () => {
    server.use(refreshSucceeds(adminSession), everyoneHasMemories());
    const { router } = renderApp('/admin');
    expect(await screen.findByRole('heading', admin)).toBeVisible();

    fireEvent.click(within(screen.getByRole('navigation')).getByRole('button', { name: 'Back' }));

    expect(await screen.findByRole('heading', home)).toBeVisible();
    expect(router.history.length).toBe(1);
  });

  it('leads to the users list, which comes back to it', async () => {
    server.use(
      refreshSucceeds(adminSession),
      usersAnswer(() => [viewingAdmin]),
    );
    const { router } = renderApp('/admin');

    fireEvent.click(await screen.findByRole('link', { name: 'Users' }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Users' })).toBeVisible();
    fireEvent.click(within(screen.getByRole('navigation')).getByRole('button', { name: 'Back' }));

    expect(await screen.findByRole('heading', admin)).toBeVisible();
    expect(router.history.canGoBack()).toBe(false);
  });

  it('is not found for a user who is not an admin', async () => {
    server.use(refreshSucceeds(miraSession));
    const { router } = renderApp('/admin');

    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeVisible();
    expect(screen.queryByRole('link', { name: 'Users' })).toBeNull();
    await act(() => router.navigate({ to: '/settings' }));
    expect(await screen.findByRole('button', { name: 'Account' })).toBeVisible();
    expect(screen.queryByRole('link', { name: 'Admin' })).toBeNull();
  });
});
