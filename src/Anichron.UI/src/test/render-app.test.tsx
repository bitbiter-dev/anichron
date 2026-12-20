import { screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { renderApp } from './render-app';
import { stopApps } from './apps';

const scrollRestorationKey = 'tsr-scroll-restoration-v1_3';

async function openLogin() {
  const rendered = renderApp('/login');
  await screen.findByRole('heading', { level: 1, name: 'Sign in to access your memories' });
  return rendered;
}

function pageHides() {
  sessionStorage.removeItem(scrollRestorationKey);
  window.dispatchEvent(new Event('pagehide'));
  return sessionStorage.getItem(scrollRestorationKey);
}

afterEach(() => {
  sessionStorage.removeItem(scrollRestorationKey);
});

describe('a rendered app', () => {
  it('saves its scroll positions when the page hides', async () => {
    await openLogin();

    expect(pageHides()).not.toBeNull();
  });

  it('leaves no listener of its router behind once unmounted', async () => {
    const { unmount } = await openLogin();

    unmount();

    expect(pageHides()).toBeNull();
  });

  it('leaves no listener of its router behind once the test’s apps stop', async () => {
    await openLogin();

    stopApps();

    expect(pageHides()).toBeNull();
  });
});
