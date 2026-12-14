import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { signOutInSettings } from '../test/account';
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
  server.use(refreshSucceeds(sessionIn(language)));
  const rendered = renderApp('/settings', options);
  const name = /^(Language|Sprache)$/;
  const row = { name: /^(Language|Sprache)/ };
  await within(rendered.container).findByRole('button', row);
  const group = () => {
    if (!screen.queryByRole('radiogroup', { name }))
      fireEvent.click(within(rendered.container).getByRole('button', row));
    return screen.getByRole('radiogroup', { name });
  };
  return {
    ...rendered,
    group,
    chosen: () => within(group()).getByRole('radio', { checked: true }),
  };
}

const options = (group: HTMLElement) =>
  within(group)
    .getAllByRole('radio')
    .map((radio) => radio.closest('label')?.textContent);

async function choose(group: HTMLElement, name: string) {
  await user().click(within(group).getByRole('radio', { name }));
}

describe('the Language setting', () => {
  it('offers System with the language it picks now, then each language under its own name', async () => {
    const { group, chosen, container } = await openSettings(null, { browser: ['de-AT', 'en'] });

    expect(chosen()).toHaveAccessibleName('System (Deutsch)');
    expect(
      within(container).getByRole('heading', { name: 'Darstellung', hidden: true }),
    ).toBeVisible();
    expect(options(group())).toEqual([
      'System (Deutsch)',
      'English',
      'Deutsch',
      'Deutsch (Schweiz)',
    ]);
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it('saves a chosen language and switches to it at once', async () => {
    const saved: (string | null)[] = [];
    server.use(languageSaves((language) => saved.push(language)));
    const { group, chosen, container } = await openSettings(null);

    await choose(group(), 'Deutsch');

    expect(
      await within(container).findByRole('heading', { name: 'Darstellung', hidden: true }),
    ).toBeVisible();
    expect(saved).toEqual(['de']);
    expect(chosen()).toHaveAccessibleName('Deutsch');
    expect(lang()).toBe('de');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('moves between the languages with the arrow keys, staying open', async () => {
    const saved: (string | null)[] = [];
    server.use(languageSaves((language) => saved.push(language)));
    const { group, chosen } = await openSettings(null);
    const system = chosen();
    act(() => {
      system.focus();
    });

    await user().keyboard('{ArrowDown}');

    await waitFor(() => {
      expect(saved).toEqual(['en']);
    });
    expect(within(group()).getByRole('radio', { name: 'English' })).toHaveFocus();
    expect(chosen()).toHaveAccessibleName('English');
  });

  it('closes once a language is tapped, showing it on its row', async () => {
    server.use(languageSaves());
    const { group, container } = await openSettings('de');

    await choose(group(), 'English');

    expect(screen.queryByRole('radiogroup', { name: 'Language' })).toBeNull();
    expect(
      await within(container).findByRole('button', { name: 'Language English' }),
    ).toBeVisible();
  });

  it('clears the language on System and follows the browser again', async () => {
    const saved: (string | null)[] = [];
    server.use(languageSaves((language) => saved.push(language)));
    const { group, chosen, container } = await openSettings('de');
    expect(chosen()).toHaveAccessibleName('Deutsch');

    await choose(group(), 'System (English)');

    expect(
      await within(container).findByRole('heading', { name: 'Appearance', hidden: true }),
    ).toBeVisible();
    expect(saved).toEqual([null]);
    expect(chosen()).toHaveAccessibleName('System (English)');
    expect(lang()).toBe('en');
  });

  it('keeps the language and says so when saving fails', async () => {
    server.use(languageFails());
    const { group, chosen, container } = await openSettings(null);

    await choose(group(), 'Deutsch (Schweiz)');

    expect(await screen.findByText("Couldn't save your language. Try again.")).toBeVisible();
    expect(
      within(container).getByRole('heading', { name: 'Appearance', hidden: true }),
    ).toBeVisible();
    expect(chosen()).toHaveAccessibleName('System (English)');
    expect(lang()).toBe('en');
  });

  it('says the device sent too much when saving is rate-limited', async () => {
    server.use(languageFails(429, 'rate_limited'));
    const { group, chosen } = await openSettings(null);

    await choose(group(), 'Deutsch');

    expect(await screen.findByText('Too many attempts from this device.')).toBeVisible();
    expect(chosen()).toHaveAccessibleName('System (English)');
  });

  it('shows the account’s language before the first screen draws', async () => {
    const { chosen, container } = await openSettings('de-CH');

    expect(chosen()).toHaveAccessibleName('Deutsch (Schweiz)');
    expect(
      within(container).getByRole('heading', { name: 'Darstellung', hidden: true }),
    ).toBeVisible();
    expect(lang()).toBe('de-CH');
  });

  it('names English in System when the browser has no translation', async () => {
    const { chosen } = await openSettings(null, { browser: ['fr-FR'] });

    expect(chosen()).toHaveAccessibleName('System (English)');
  });

  it('shows English as chosen apart from System, though the text stays the same', async () => {
    server.use(languageSaves());
    const { group, chosen, container } = await openSettings(null);

    await choose(group(), 'English');

    await waitFor(() => {
      expect(chosen()).toHaveAccessibleName('English');
    });
    expect(
      within(container).getByRole('heading', { name: 'Appearance', hidden: true }),
    ).toBeVisible();
  });

  it('treats a stored language it has no translation for as System', async () => {
    const { chosen } = await openSettings('fr', { browser: ['de-CH'] });

    expect(chosen()).toHaveAccessibleName('System (Deutsch (Schweiz))');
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

    await user().click(
      screen.getByRole('button', { name: 'Anichron zum Home-Bildschirm hinzufügen' }),
    );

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
      expected === 'en'
        ? 'Sign in to access your memories'
        : 'Melde dich an, um deine Erinnerungen zu sehen',
    );
    expect(lang()).toBe(expected);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it.each([
    [['de-CH'], 'Anichron ist nicht erreichbar', 'de-CH'],
    [['en-US'], "Can't reach Anichron", 'en'],
  ])(
    'sets the page language on the start-failed screen for %j',
    async (browser, title, expected) => {
      server.use(refreshRespondsWith(() => HttpResponse.error()));
      renderApp('/', { browser });

      expect(await screen.findByRole('heading', { level: 1, name: title })).toBeVisible();
      expect(lang()).toBe(expected);
    },
  );

  it('counts down in German plurals', async () => {
    server.use(loginFails(429, problem(429, 'sign_in_cooldown'), { 'Retry-After': '2' }));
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
    await screen.findByRole('heading', { level: 1, name: 'Sign in to access your memories' });

    signIn('mira');

    expect(await screen.findByRole('link', { name: 'Einstellungen' })).toBeVisible();
    expect(lang()).toBe('de');
  });

  it('is forgotten on sign-out, so the login screen follows the browser', async () => {
    server.use(logoutSucceeds());
    await openSettings('de');

    fireEvent.click(screen.getByRole('button', { name: 'Konto' }));
    fireEvent.click(screen.getByRole('button', { name: 'Abmelden' }));

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Sign in to access your memories' }),
    ).toBeVisible();
    expect(lang()).toBe('en');
  });

  it('switches when a session renewal brings a new one from another device', async () => {
    const { container } = await openSettings(null);
    server.use(refreshSucceeds(sessionIn('de')));

    await advance(720_000);

    expect(
      within(container).getByRole('heading', { name: 'Darstellung', hidden: true }),
    ).toBeVisible();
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

    await choose(here.group(), 'Deutsch (Schweiz)');

    expect(
      await within(there.container).findByRole('heading', { name: 'Darstellung', hidden: true }),
    ).toBeVisible();
    expect(there.chosen()).toHaveAccessibleName('Deutsch (Schweiz)');
  });

  it('show a language chosen elsewhere even when the text stays the same', async () => {
    const tabs = sharedTabs();
    server.use(languageSaves(), profileAnswers({ language: 'en' }));
    const here = await openSettings(null, { tabs: tabs.tab() });
    const there = await openSettings(null, { tabs: tabs.tab() });

    await choose(here.group(), 'English');

    await waitFor(() => {
      expect(there.chosen()).not.toHaveAccessibleName(/System/);
    });
    expect(there.chosen()).toHaveAccessibleName('English');
  });

  it('keep their language when the account cannot be read', async () => {
    const tabs = sharedTabs();
    server.use(languageSaves(), refreshFails());
    const here = await openSettings(null, { tabs: tabs.tab() });
    const there = await openSettings(null, { tabs: tabs.tab() });
    server.use(profileFails());

    await choose(here.group(), 'Deutsch');
    await within(here.container).findByRole('heading', { name: 'Darstellung', hidden: true });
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

    signOutInSettings(within(there.container));
    expect(
      await screen.findAllByRole('heading', { level: 1, name: 'Sign in to access your memories' }),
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

    await choose(here.group(), 'Deutsch');
    await within(here.container).findByRole('heading', { name: 'Darstellung', hidden: true });
    await advance(0);

    expect(there.i18n.language).toBe('en');
  });
});
