import { screen } from '@testing-library/react';
import { act } from 'react';
import { describe, expect, it } from 'vitest';
import { renderApp } from '../test/render-app';

describe('the page language', () => {
  it('follows the app’s language', async () => {
    const { i18n } = renderApp('/login');
    await screen.findByRole('heading', { level: 1 });

    expect(document.documentElement).toHaveAttribute('lang', 'en');
    await act(() => i18n.changeLanguage('de'));
    expect(document.documentElement).toHaveAttribute('lang', 'de');
  });

  it('falls back to English text for a language with no translation', async () => {
    const { i18n } = renderApp('/login');
    await screen.findByRole('heading', { level: 1 });

    await act(() => i18n.changeLanguage('fr'));

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent(
      'Sign in to access your memories',
    );
    expect(document.documentElement).toHaveAttribute('lang', 'fr');
  });

  it('stops following once the app is gone', async () => {
    const { i18n, unmount } = renderApp('/login');
    await screen.findByRole('heading', { level: 1 });

    unmount();
    await i18n.changeLanguage('de');
    expect(document.documentElement).toHaveAttribute('lang', 'en');
  });
});
