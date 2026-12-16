import { fireEvent, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { refreshSucceeds } from '../test/handlers/auth';
import { renderApp } from '../test/render-app';
import { server } from '../test/server';

function pressAndHold(target: Element, pointerType?: string) {
  const init = { bubbles: true, cancelable: true };
  return fireEvent(
    target,
    pointerType === undefined
      ? new MouseEvent('contextmenu', init)
      : new PointerEvent('contextmenu', { ...init, pointerType }),
  );
}

async function settingsTab() {
  server.use(refreshSucceeds());
  renderApp('/settings');
  await screen.findByRole('heading', { level: 1, name: 'Settings' });
  return within(screen.getByRole('navigation')).getByRole('link', { name: 'Settings' });
}

async function loginField() {
  renderApp('/login');
  return screen.findByLabelText('Username or email');
}

describe('a long press', () => {
  it('opens no menu or preview on a bottom bar tab', async () => {
    const link = await settingsTab();

    expect(pressAndHold(link, 'touch')).toBe(false);
  });

  it('keeps the menu in a text field, for copy and paste', async () => {
    const field = await loginField();

    expect(pressAndHold(field, 'touch')).toBe(true);
  });

  it('keeps the menu of a right click', async () => {
    const link = await settingsTab();

    expect(pressAndHold(link, 'mouse')).toBe(true);
  });

  it('keeps the menu when the browser does not say what pressed', async () => {
    const link = await settingsTab();

    expect(pressAndHold(link)).toBe(true);
  });
});
