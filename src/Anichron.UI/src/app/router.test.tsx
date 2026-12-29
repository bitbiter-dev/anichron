import type { AnyRoute } from '@tanstack/react-router';
import { fireEvent, screen } from '@testing-library/react';
import { expect, it } from 'vitest';
import { refreshSucceeds } from '../test/handlers/auth';
import { homeHeading } from '../test/home';
import { renderApp } from '../test/render-app';
import { server } from '../test/server';

const adminRole = '/signed-in/shell/admin';

function asksForAdminRole(route: AnyRoute | undefined): boolean {
  return (
    route !== undefined &&
    (route.id === adminRole || asksForAdminRole(route.parentRoute as AnyRoute | undefined))
  );
}

it('keeps every admin address under the route that asks for the admin role', async () => {
  const { router } = renderApp('/login');
  await screen.findByRole('heading', { level: 1, name: 'Sign in to access your memories' });
  const admin = Object.values<AnyRoute>(router.routesById).filter(({ fullPath }) =>
    /^\/admin(\/|$)/.test(String(fullPath)),
  );

  expect(admin.map(({ fullPath }) => String(fullPath))).toContain('/admin/work-items');
  expect(admin.filter((route) => !asksForAdminRole(route)).map(({ id }) => String(id))).toEqual([]);
});

it('leads from an unknown page to Home', async () => {
  server.use(refreshSucceeds());
  const { router } = renderApp('/nowhere');
  expect(await screen.findByRole('heading', { level: 1, name: 'Page not found' })).toBeVisible();

  fireEvent.click(screen.getByRole('link', { name: 'Go to On This Day' }));

  expect(await screen.findByRole('heading', homeHeading)).toBeVisible();
  expect(router.state.location.href).toBe('/');
});
