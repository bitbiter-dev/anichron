import { fireEvent, screen, within } from '@testing-library/react';

type Scope = Pick<typeof screen, 'getByRole'>;

export function openAccount(scope: Scope = screen) {
  fireEvent.click(scope.getByRole('button', { name: 'Account' }));
  return within(screen.getByRole('dialog', { name: 'Account' }));
}

export function signOutInSettings(scope: Scope = screen) {
  fireEvent.click(openAccount(scope).getByRole('button', { name: 'Sign out' }));
}
