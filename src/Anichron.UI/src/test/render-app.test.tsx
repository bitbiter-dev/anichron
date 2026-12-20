import { screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { renderApp } from './render-app';
import { stopApps } from './apps';

async function openLogin() {
  const rendered = renderApp('/login');
  await screen.findByRole('heading', { level: 1, name: 'Sign in to access your memories' });
  return rendered;
}

function savedOnPageHide() {
  sessionStorage.clear();
  window.dispatchEvent(new Event('pagehide'));
  return sessionStorage.length;
}

afterEach(() => {
  sessionStorage.clear();
});

describe('a rendered app', () => {
  it('saves its scroll positions when the page hides', async () => {
    await openLogin();

    expect(savedOnPageHide()).toBeGreaterThan(0);
  });

  it('leaves no listener of its router behind once unmounted', async () => {
    const { unmount } = await openLogin();

    unmount();

    expect(savedOnPageHide()).toBe(0);
  });

  it('leaves no listener of its router behind once the test’s apps stop', async () => {
    await openLogin();

    stopApps();

    expect(savedOnPageHide()).toBe(0);
  });

  it.each([
    ['window', () => window],
    ['document', () => document],
  ])('keeps a listener added on the %s after it started, once unmounted', async (_, target) => {
    const { unmount } = await openLogin();
    let heard = 0;
    target().addEventListener('pagehide', () => {
      heard++;
    });

    unmount();
    target().dispatchEvent(new Event('pagehide'));

    expect(heard).toBe(1);
  });
});
