import type { AnyRoute } from '@tanstack/react-router';
import { screen } from '@testing-library/react';
import { expect, it } from 'vitest';
import { renderApp } from '../test/render-app';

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
