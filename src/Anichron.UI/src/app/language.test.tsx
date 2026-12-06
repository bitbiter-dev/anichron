import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { describe, expect, it, vi } from 'vitest';
import { axeResults } from '../test/axe';
import {
  loginFails,
  loginSucceeds,
  logoutSucceeds,
  problem,
  refreshFails,
  refreshRespondsWith,
  refreshSucceeds,
} from '../test/handlers/auth';
import { preferencesSucceed } from '../test/handlers/preferences';
import {
  languageFails,
  languageSaves,
  profileAnswers,
  profileCounts,
  profileFails,
  sessionIn,
} from '../test/handlers/profile';
import { renderApp, type AppOptions } from '../test/render-app';
import { server } from '../test/server';
import { signIn } from '../test/session';
import { sharedTabs } from '../test/tabs';
import { advance, user } from '../test/time';

const lang = () => document.documentElement.getAttribute('lang');

async function openSettings(language: string | null, options: AppOptions = {}) {
  server.use(refreshSucceeds(sessionIn(language)), ...preferencesSucceed());
  const rendered = renderApp('/settings', options);
  const name = /(Language|Sprache)$/;
  await within(rendered.container).findByRole('button', { name });
  return { ...rendered, select: () => within(rendered.container).getByRole('button', { name }) };
}

const options = () => screen.getAllByRole('option').map((option) => option.textContent);

async function choose(select: HTMLElement, name: string) {
  const u = user();
  await u.click(select);
  await u.click(screen.getByRole('option', { name }));
}

describe('the Language setting', () => {
  it('offers System with the language it picks now, then each language under its own name', async () => {
    const { select, container } = await openSettings(null, { browser: ['de-AT', 'en'] });

    expect(select()).toHaveTextContent('System (Deutsch)');
    expect(within(container).getByRole('heading', { name: 'Darstellung' })).toBeVisible();
    await user().click(select());
    expect(options()).toEqual(['System (Deutsch)', 'English', 'Deutsch', 'Deutsch (Schweiz)']);
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it('saves a chosen language and switches to it at once', async () => {
    const saved: (string | null)[] = [];
    server.use(languageSaves((language) => saved.push(language)));
    const { select, container } = await openSettings(null);

    await choose(select(), 'Deutsch');

    expect(await within(container).findByRole('heading', { name: 'Darstellung' })).toBeVisible();
    expect(saved).toEqual(['de']);
    expect(select()).toHaveTextContent('Deutsch');
    expect(lang()).toBe('de');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('clears the language on System and follows the browser again', async () => {
    const saved: (string | null)[] = [];
    server.use(languageSaves((language) => saved.push(language)));
    const { select, container } = await openSettings('de');
    expect(select()).toHaveTextContent('Deutsch');

    await choose(select(), 'System (English)');

    expect(await within(container).findByRole('heading', { name: 'Appearance' })).toBeVisible();
    expect(saved).toEqual([null]);
    expect(select()).toHaveTextContent('System (English)');
    expect(lang()).toBe('en');
  });

  it('keeps the language and says so when saving fails', async () => {
    server.use(languageFails());
    const { select, container } = await openSettings(null);

    await choose(select(), 'Deutsch (Schweiz)');

    expect(await screen.findByText("Couldn't save your language. Try again.")).toBeVisible();
    expect(within(container).getByRole('heading', { name: 'Appearance' })).toBeVisible();
    expect(select()).toHaveTextContent('System (English)');
    expect(lang()).toBe('en');
  });

  it('shows the account’s language before the first screen draws', async () => {
    const { select, container } = await openSettings('de-CH');

    expect(select()).toHaveTextContent('Deutsch (Schweiz)');
    expect(within(container).getByRole('heading', { name: 'Darstellung' })).toBeVisible();
    expect(lang()).toBe('de-CH');
  });

  it('names English in System when the browser has no translation', async () => {
    const { select } = await openSettings(null, { browser: ['fr-FR'] });

    expect(select()).toHaveTextContent('System (English)');
  });

  it('shows English as chosen apart from System, though the text stays the same', async () => {
    server.use(languageSaves());
    const { select, container } = await openSettings(null);

    await choose(select(), 'English');

    expect(await within(container).findByRole('button', { name: /^English/ })).toBeVisible();
    expect(select()).not.toHaveTextContent('System');
  });

  it('treats a stored language it has no translation for as System', async () => {
    const { select } = await openSettings('fr', { browser: ['de-CH'] });

    expect(select()).toHaveTextContent('System (Deutsch (Schweiz))');
    expect(lang()).toBe('de-CH');
  });
});

describe('Swiss German', () => {
  const iPhone =
    'Mozilla/5.0 (iPhone; CPU iPhone OS 26_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/26.1 Mobile/15E148 Safari/604.1';

  it.each([
    ['de', 'Schließen'],
    ['de-CH', 'Schliessen'],
  ])('in %s writes %s', async (language, close) => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(iPhone);
    await openSettings(language);

    await user().click(screen.getByRole('button', { name: 'App installieren' }));

    expect(screen.getByText(close)).toBeVisible();
  });
});

describe('the language before sign-in', () => {
  it.each([
    [['de-CH'], 'de-CH'],
    [['de-LI'], 'de-CH'],
    [['de-AT'], 'de'],
    [['de'], 'de'],
    [['fr-FR', 'de-DE'], 'de'],
    [['en-GB', 'de'], 'en'],
    [['fr'], 'en'],
  ])('follows the browser’s %j as %s', async (browser, expected) => {
    const { container } = renderApp('/login', { browser });

    const heading = await screen.findByRole('heading', { level: 1 });

    expect(heading).toHaveTextContent(
      expected === 'en' ? 'Sign in to Anichron' : 'Bei Anichron anmelden',
    );
    expect(lang()).toBe(expected);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('sets the page language on the start-failed screen too', async () => {
    server.use(refreshRespondsWith(() => HttpResponse.error()));
    renderApp('/', { browser: ['de-CH'] });

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Anichron ist nicht erreichbar' }),
    ).toBeVisible();
    expect(lang()).toBe('de-CH');
  });

  it('counts down in German plurals', async () => {
    server.use(loginFails(429, problem(429, 'account_locked'), { 'Retry-After': '2' }));
    renderApp('/login', { browser: ['de'] });
    await screen.findByRole('heading', { level: 1 });

    fireEvent.change(screen.getByLabelText('Benutzername oder E-Mail'), {
      target: { value: 'mira' },
    });
    fireEvent.change(screen.getByLabelText('Passwort'), { target: { value: 'hunter2' } });
    fireEvent.click(screen.getByRole('button', { name: 'Anmelden' }));

    expect(await screen.findByText('Du kannst es in 2 Sekunden erneut versuchen.')).toBeVisible();
    await advance(1000);
    expect(screen.getByText('Du kannst es in 1 Sekunde erneut versuchen.')).toBeVisible();
  });
});

describe('the account’s language', () => {
  it('applies once signed in', async () => {
    server.use(refreshFails(), loginSucceeds(undefined, sessionIn('de')));
    renderApp('/login');
    await screen.findByRole('heading', { level: 1, name: 'Sign in to Anichron' });

    signIn('mira');

    expect(await screen.findByRole('link', { name: 'Einstellungen' })).toBeVisible();
    expect(lang()).toBe('de');
  });

  it('is forgotten on sign-out, so the login screen follows the browser', async () => {
    server.use(logoutSucceeds());
    await openSettings('de');

    fireEvent.click(screen.getByRole('button', { name: 'Abmelden' }));

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Sign in to Anichron' }),
    ).toBeVisible();
    expect(lang()).toBe('en');
  });

  it('switches when a session renewal brings a new one from another device', async () => {
    const { container } = await openSettings(null);
    server.use(refreshSucceeds(sessionIn('de')));

    await advance(720_000);

    expect(within(container).getByRole('heading', { name: 'Darstellung' })).toBeVisible();
    expect(lang()).toBe('de');
  });

  it('stops following the session once the app is gone', async () => {
    server.use(loginSucceeds(undefined, sessionIn('de')));
    const { i18n, router, unmount } = await openSettings(null);
    unmount();

    let signedIn = false;
    void router.options.context.api.session
      .login({ usernameOrEmail: 'mira', password: 'x' })
      .then(() => (signedIn = true));
    await waitFor(() => {
      expect(signedIn).toBe(true);
    });

    expect(i18n.language).toBe('en');
  });
});

describe('other tabs', () => {
  it('switch with the tab where the language changed, reading it from the account', async () => {
    const tabs = sharedTabs();
    server.use(languageSaves(), profileAnswers({ language: 'de-CH' }));
    const here = await openSettings(null, { tabs: tabs.tab() });
    const there = await openSettings(null, { tabs: tabs.tab() });

    await choose(here.select(), 'Deutsch (Schweiz)');

    expect(
      await within(there.container).findByRole('heading', { name: 'Darstellung' }),
    ).toBeVisible();
    expect(there.select()).toHaveTextContent('Deutsch (Schweiz)');
  });

  it('show a language chosen elsewhere even when the text stays the same', async () => {
    const tabs = sharedTabs();
    server.use(languageSaves(), profileAnswers({ language: 'en' }));
    const here = await openSettings(null, { tabs: tabs.tab() });
    const there = await openSettings(null, { tabs: tabs.tab() });

    await choose(here.select(), 'English');

    await waitFor(() => {
      expect(there.select()).not.toHaveTextContent('System');
    });
    expect(there.select()).toHaveTextContent('English');
  });

  it('keep their language when the account cannot be read', async () => {
    const tabs = sharedTabs();
    server.use(languageSaves(), refreshFails());
    const here = await openSettings(null, { tabs: tabs.tab() });
    const there = await openSettings(null, { tabs: tabs.tab() });
    server.use(profileFails());

    await choose(here.select(), 'Deutsch');
    await within(here.container).findByRole('heading', { name: 'Darstellung' });
    await advance(0);

    expect(there.i18n.language).toBe('en');
  });

  it('read nothing on other tab messages', async () => {
    const tabs = sharedTabs();
    let reads = 0;
    server.use(
      logoutSucceeds(),
      profileCounts(() => reads++),
    );
    await openSettings(null, { tabs: tabs.tab() });
    const there = await openSettings(null, { tabs: tabs.tab() });

    fireEvent.click(within(there.container).getByRole('button', { name: 'Sign out' }));
    expect(
      await screen.findAllByRole('heading', { level: 1, name: 'Sign in to Anichron' }),
    ).toHaveLength(2);
    await advance(0);

    expect(reads).toBe(0);
  });

  it('stop following once the app is gone', async () => {
    const tabs = sharedTabs();
    server.use(languageSaves(), profileAnswers({ language: 'de' }));
    const here = await openSettings(null, { tabs: tabs.tab() });
    const there = await openSettings(null, { tabs: tabs.tab() });
    there.unmount();

    await choose(here.select(), 'Deutsch');
    await within(here.container).findByRole('heading', { name: 'Darstellung' });
    await advance(0);

    expect(there.i18n.language).toBe('en');
  });
});
