import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import type { Tabs } from '../../api/tabs';
import { adminSession, logoutSucceeds, problem, refreshSucceeds } from '../../test/handlers/auth';
import { everyoneHasMemories, hold } from '../../test/handlers/flashbacks';
import {
  glassFails,
  glassSaves,
  profileAnswers,
  sessionWith,
  yearTransitionFails,
  yearTransitionSaves,
} from '../../test/handlers/profile';
import { perSchemeThemeColourTags, surfaceColour, themeColourTags } from '../../test/index-head';
import { renderApp } from '../../test/render-app';
import { server } from '../../test/server';
import { sharedTabs } from '../../test/tabs';
import { advance, user } from '../../test/time';
import { homeHeading } from '../../test/home';
import { motions } from '../../test/reduced-motion';
import { reduceTransparency } from '../../test/reduced-transparency';

async function openSettings() {
  server.use(refreshSucceeds());
  const rendered = renderApp('/settings');
  const themes = await within(rendered.container).findByRole('radiogroup', { name: 'Theme' });
  return { ...rendered, theme: (name: string) => within(themes).getByRole('radio', { name }) };
}

const root = () => document.documentElement;

describe('the theme choice', () => {
  it('offers System, Light and Dark, and starts on System following the device', async () => {
    const { theme, container } = await openSettings();

    expect(
      within(screen.getByRole('radiogroup', { name: 'Theme' }))
        .getAllByRole('radio')
        .map((radio) => radio.closest('label')?.textContent),
    ).toEqual(['System', 'Light', 'Dark']);
    expect(theme('System')).toBeChecked();
    expect(root()).not.toHaveAttribute('data-theme');
    expect(themeColourTags()).toEqual(perSchemeThemeColourTags());
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('applies Dark at once, with the dark surface as the theme colour', async () => {
    const { theme, container } = await openSettings();

    fireEvent.click(theme('Dark'));

    expect(theme('Dark')).toBeChecked();
    expect(root()).toHaveAttribute('data-theme', 'dark');
    expect(themeColourTags()).toEqual([
      `any scheme: ${surfaceColour('dark')}`,
      ...perSchemeThemeColourTags(),
    ]);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('applies Light at once, with the light surface as the theme colour', async () => {
    const { theme } = await openSettings();
    fireEvent.click(theme('Dark'));

    fireEvent.click(theme('Light'));

    expect(root()).toHaveAttribute('data-theme', 'light');
    expect(themeColourTags()).toEqual([
      `any scheme: ${surfaceColour('light')}`,
      ...perSchemeThemeColourTags(),
    ]);
  });

  it('goes back to following the device on System', async () => {
    const { theme } = await openSettings();
    fireEvent.click(theme('Dark'));

    fireEvent.click(theme('System'));

    expect(root()).not.toHaveAttribute('data-theme');
    expect(themeColourTags()).toEqual(perSchemeThemeColourTags());
  });

  it('is remembered on this device', async () => {
    const first = await openSettings();
    fireEvent.click(first.theme('Dark'));
    first.unmount();
    root().removeAttribute('data-theme');

    const { theme } = await openSettings();

    expect(theme('Dark')).toBeChecked();
    expect(root()).toHaveAttribute('data-theme', 'dark');
  });

  it('forgets a remembered choice on System', async () => {
    const first = await openSettings();
    fireEvent.click(first.theme('Light'));
    fireEvent.click(first.theme('System'));
    first.unmount();

    const { theme } = await openSettings();

    expect(theme('System')).toBeChecked();
    expect(root()).not.toHaveAttribute('data-theme');
  });

  it('follows a change made in another tab', async () => {
    const other = await openSettings();
    fireEvent.click(other.theme('Light'));
    const { theme } = await openSettings();
    fireEvent.click(other.theme('Dark'));
    expect(theme('Light')).toBeChecked();

    fireEvent(window, new StorageEvent('storage'));

    expect(theme('Dark')).toBeChecked();
    expect(root()).toHaveAttribute('data-theme', 'dark');
  });

  it('stops following other tabs once the app is closed', async () => {
    const { theme, unmount } = await openSettings();
    fireEvent.click(theme('Dark'));
    unmount();
    root().removeAttribute('data-theme');

    fireEvent(window, new StorageEvent('storage'));

    expect(root()).not.toHaveAttribute('data-theme');
  });

  it('moves between the options with the arrow keys', async () => {
    const { theme } = await openSettings();
    const keyboard = user();
    await keyboard.tab();
    expect(screen.getByRole('link', { name: 'Change password' })).toHaveFocus();
    await keyboard.tab();
    expect(theme('System')).toHaveFocus();

    await keyboard.keyboard('{ArrowRight}');

    expect(theme('Light')).toBeChecked();
    expect(root()).toHaveAttribute('data-theme', 'light');
  });

  it('follows the device when storage is blocked, and still applies a choice for now', async () => {
    localStorage.setItem('anichron.theme', 'dark');
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new DOMException('blocked', 'SecurityError');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new DOMException('blocked', 'SecurityError');
    });
    const { theme } = await openSettings();
    expect(theme('System')).toBeChecked();
    expect(root()).not.toHaveAttribute('data-theme');

    fireEvent.click(theme('Light'));

    expect(theme('Light')).toBeChecked();
    expect(root()).toHaveAttribute('data-theme', 'light');
  });
});

describe('the account section', () => {
  const cards = () => [...screen.getByRole('main').children];

  it('comes first, showing who is signed in with a row to change the password', async () => {
    const { container } = await openSettings();

    const account = cards()[0] as HTMLElement;
    expect(within(account).getByRole('heading', { level: 2, name: 'Account' })).toBeInTheDocument();
    expect(account).toHaveTextContent(/^AccountMmiraChange password$/);
    expect(within(account).queryByText('Admin')).toBeNull();
    const change = within(account).getByRole('link', { name: 'Change password' });
    expect(change).toHaveAttribute('href', '/settings/password');
    expect(change.querySelector('svg')).toHaveAttribute('aria-hidden', 'true');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('is purely personal for an admin, with no Admin label and no admin rows', async () => {
    server.use(refreshSucceeds(adminSession));
    renderApp('/settings');

    const account = await screen.findByRole('region', { name: 'Account' });
    expect(account).toHaveTextContent(/^AccountAaliceChange password$/);
    expect(screen.queryByRole('heading', { name: 'Administration' })).toBeNull();
    expect(screen.queryByRole('link', { name: 'Work queue' })).toBeNull();
  });

  it.each(['light', 'dark'] as const)(
    'ends with Sign out in a card of its own, readable in the %s theme',
    async (name) => {
      const { container, theme } = await openSettings();
      fireEvent.click(theme(name === 'light' ? 'Light' : 'Dark'));

      const last = cards().at(-1) as HTMLElement;
      expect(
        within(last)
          .getAllByRole('button')
          .map((b) => b.textContent),
      ).toEqual(['Sign out']);
      expect(last).toHaveTextContent(/^Sign out$/);
      expect(await axeResults(container)).toHaveNoViolations();
    },
  );

  it('signs out at once, without asking first', async () => {
    let logouts = 0;
    server.use(logoutSucceeds(() => logouts++));
    const { router } = await openSettings();

    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }));

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Sign in to access your memories' }),
    ).toBeVisible();
    expect(router.state.location.pathname).toBe('/login');
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(logouts).toBe(1);
  });
});

describe('the install row', () => {
  const iPhone =
    'Mozilla/5.0 (iPhone; CPU iPhone OS 26_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/26.1 Mobile/15E148 Safari/604.1';

  const pixel =
    'Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Mobile Safari/537.36';
  const desktop =
    'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36';

  const mac =
    'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/26.1 Safari/605.1.15';

  const browsingOn = (userAgent: string, touchPoints = 0) => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(userAgent);
    Object.defineProperty(navigator, 'maxTouchPoints', { value: touchPoints, configurable: true });
  };

  const offerPrompt = (outcome: 'accepted' | 'dismissed' = 'accepted') => {
    const event = Object.assign(new Event('beforeinstallprompt', { cancelable: true }), {
      prompt: vi.fn(() => Promise.resolve()),
      userChoice: Promise.resolve({ outcome, platform: 'web' }),
    });
    act(() => {
      window.dispatchEvent(event);
    });
    return event;
  };

  const row = () => screen.queryByRole('button', { name: 'Install the app' });
  const tapRow = () => user().click(getRow());
  const dialog = () => screen.queryByRole('dialog', { name: 'Install the app' });
  const getDialog = () => screen.getByRole('dialog', { name: 'Install the app' });
  const getRow = () => screen.getByRole('button', { name: 'Install the app' });
  const androidText =
    'To install Anichron, open the browser menu, then tap Add to Home screen or Install app.';

  afterEach(() => {
    Reflect.deleteProperty(navigator, 'standalone');
    Reflect.deleteProperty(navigator, 'maxTouchPoints');
  });

  const iconName = (icon: SVGElement) => /lucide-([a-z-]+)$/.exec(icon.classList[1] ?? '')?.[1];
  const shapeOf = (icon: SVGElement) =>
    /rounded-(full|field)/.exec(icon.parentElement?.className ?? '')?.[1];
  const safariSteps = ['Tap Share', 'Tap View More', 'Tap Add to Home Screen'];
  const safariIcons = ['share', 'ellipsis', 'square-plus'];
  const steps = () =>
    within(getDialog())
      .getAllByRole('listitem')
      .map((step) => step.textContent);
  const stepIcons = () =>
    within(getDialog())
      .getAllByRole('listitem')
      .map((step) => iconName(step.querySelector('svg') as SVGElement));

  it('is one row with an icon and a chevron', async () => {
    browsingOn(iPhone);
    await openSettings();

    const icons = [...getRow().querySelectorAll('svg')];
    expect(icons.map(iconName)).toEqual(['square-plus', 'chevron-right']);
    for (const icon of icons) expect(icon).toHaveAttribute('aria-hidden', 'true');
    expect(screen.queryByRole('heading', { name: 'Install the app' })).toBeNull();
  });

  it('shows the steps for Safari on an iPhone in a dialog, each with its icon', async () => {
    browsingOn(iPhone);
    await openSettings();

    await tapRow();

    expect(steps()).toEqual(safariSteps);
    const icons = within(getDialog())
      .getAllByRole('listitem')
      .map((step) => step.querySelector('svg') as SVGElement);
    for (const icon of icons) expect(icon).toHaveAttribute('aria-hidden', 'true');
    expect(icons.map((icon) => [iconName(icon), shapeOf(icon)])).toEqual([
      ['share', 'full'],
      ['ellipsis', 'full'],
      ['square-plus', 'field'],
    ]);
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it.each([
    [
      'its close button',
      () => user().click(within(getDialog()).getByRole('button', { name: 'Close' })),
    ],
    ['Escape', () => user().keyboard('{Escape}')],
  ])('closes the steps with %s', async (_, close) => {
    browsingOn(iPhone);
    await openSettings();
    await tapRow();

    await close();

    expect(dialog()).toBeNull();
    expect(row()).toBeVisible();
  });

  it.each([
    [
      'Chrome',
      'Mozilla/5.0 (iPhone; CPU iPhone OS 26_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) CriOS/142.0.7444.46 Mobile/15E148 Safari/604.1',
      ['Tap More', 'Tap Share', 'Tap Add to Home Screen'],
      ['ellipsis', 'share', 'square-plus'],
    ],
    [
      'Firefox',
      'Mozilla/5.0 (iPhone; CPU iPhone OS 26_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) FxiOS/145.0 Mobile/15E148 Safari/605.1.15',
      safariSteps,
      safariIcons,
    ],
    [
      'another browser',
      'Mozilla/5.0 (iPhone; CPU iPhone OS 26_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) EdgiOS/142.0.3595.53 Version/26.0 Mobile/15E148 Safari/604.1',
      safariSteps,
      safariIcons,
    ],
  ])('shows the steps for %s on an iPhone', async (_, userAgent, expected, icons) => {
    browsingOn(userAgent);
    await openSettings();

    await tapRow();

    expect(steps()).toEqual(expected);
    expect(stepIcons()).toEqual(icons);
  });

  it('shows the same steps on an iPad asking for the mobile site', async () => {
    browsingOn(
      'Mozilla/5.0 (iPad; CPU OS 26_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/26.1 Mobile/15E148 Safari/604.1',
    );
    await openSettings();

    await tapRow();

    expect(steps()).toEqual(safariSteps);
  });

  it('shows the same steps on an iPad, which Safari presents as a Mac', async () => {
    browsingOn(mac, 5);
    await openSettings();

    await tapRow();

    expect(steps()).toEqual(safariSteps);
  });

  it('is hidden in Safari on a Mac', async () => {
    browsingOn(mac);
    await openSettings();

    expect(row()).toBeNull();
  });

  it('is hidden in the installed app', async () => {
    browsingOn(iPhone);
    vi.spyOn(window, 'matchMedia').mockImplementation(
      (media) => ({ matches: media === '(display-mode: standalone)' }) as MediaQueryList,
    );
    const { container } = await openSettings();

    expect(row()).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('is hidden in the app installed from Safari on an iPhone', async () => {
    browsingOn(iPhone);
    Object.defineProperty(navigator, 'standalone', { value: true, configurable: true });
    await openSettings();

    expect(row()).toBeNull();
  });

  it('explains the browser menu in a dialog on Android when the browser offers no prompt', async () => {
    browsingOn(pixel);
    await openSettings();
    expect(screen.queryByText(androidText)).toBeNull();

    await tapRow();

    expect(within(getDialog()).getByText(androidText)).toBeVisible();
    expect(within(getDialog()).queryByRole('list')).toBeNull();
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it('is hidden on another browser that offers no prompt', async () => {
    browsingOn(desktop);
    const { container } = await openSettings();

    expect(row()).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('fires the browser prompt on Android in place of the dialog', async () => {
    browsingOn(pixel);
    const { container } = await openSettings();
    const prompt = offerPrompt();
    expect(prompt.defaultPrevented).toBe(true);

    fireEvent.click(getRow());

    expect(prompt.prompt).toHaveBeenCalledOnce();
    expect(dialog()).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('disappears once the prompt is accepted', async () => {
    browsingOn(pixel);
    const { container } = await openSettings();
    offerPrompt('accepted');

    fireEvent.click(getRow());

    await waitFor(() => {
      expect(row()).toBeNull();
    });
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('goes back to the browser menu once the prompt is dismissed, since it fires only once', async () => {
    browsingOn(pixel);
    await openSettings();
    const prompt = offerPrompt('dismissed');
    fireEvent.click(getRow());
    await waitFor(() => {
      expect(prompt.prompt).toHaveBeenCalledOnce();
    });
    await act(() => prompt.userChoice);

    await tapRow();

    expect(within(getDialog()).getByText(androidText)).toBeVisible();
    expect(prompt.prompt).toHaveBeenCalledOnce();
  });

  it('keeps a prompt that came before Settings opened, on another browser', async () => {
    browsingOn(desktop);
    server.use(refreshSucceeds(), everyoneHasMemories());
    const { container, router } = renderApp('/');
    expect(await screen.findByRole('heading', homeHeading)).toBeVisible();
    const prompt = offerPrompt();

    await act(() => router.navigate({ to: '/settings' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Install the app' }));

    expect(prompt.prompt).toHaveBeenCalledOnce();
    expect(dialog()).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('asks the browser only once while its prompt is open', async () => {
    browsingOn(pixel);
    await openSettings();
    const prompt = offerPrompt('dismissed');

    fireEvent.click(getRow());
    fireEvent.click(getRow());

    expect(prompt.prompt).toHaveBeenCalledOnce();
  });

  it('disappears once the browser installs the app from its own menu', async () => {
    browsingOn(pixel);
    await openSettings();
    offerPrompt();

    act(() => {
      window.dispatchEvent(new Event('appinstalled'));
    });

    expect(row()).toBeNull();
  });
});

describe('the year transition switch', () => {
  const toggle = (container: HTMLElement = document.body) =>
    within(container).getByRole('switch', { name: 'Year transition' });

  it.each(motions)('settles off and back on under %s', async (_, motion) => {
    motion();
    server.use(yearTransitionSaves(() => undefined));
    const { container } = await openSettings();

    await user().click(toggle());
    await waitFor(() => {
      expect(toggle()).not.toBeChecked();
    });
    await user().click(toggle());
    await waitFor(() => {
      expect(toggle()).toBeChecked();
    });
    await advance(1000);

    expect(toggle()).toBeChecked();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('is on when the account has it on', async () => {
    const { container } = await openSettings();

    expect(toggle()).toBeChecked();
    expect(toggle()).toBeEnabled();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('is off when the account has it off', async () => {
    server.use(refreshSucceeds(sessionWith({ storyYearTransitionEnabled: false })));
    renderApp('/settings');

    await screen.findByRole('radiogroup', { name: 'Theme' });

    expect(toggle()).not.toBeChecked();
  });

  it('moves only once the account has saved it, keeping the rest of the account', async () => {
    const saved: boolean[] = [];
    const save = hold();
    server.use(yearTransitionSaves((enabled) => saved.push(enabled), save.until));
    await openSettings();

    await user().click(toggle());
    await waitFor(() => {
      expect(saved).toEqual([false]);
    });
    expect(toggle()).toBeChecked();
    save.release();

    await waitFor(() => {
      expect(toggle()).not.toBeChecked();
    });
    expect(screen.getByText('mira')).toBeVisible();
  });

  it('keeps its place and says so when saving fails', async () => {
    server.use(yearTransitionFails(500, 'internal'));
    await openSettings();

    await user().click(toggle());

    expect(await screen.findByText("Couldn't save the year transition. Try again.")).toBeVisible();
    expect(toggle()).toBeChecked();
  });

  it('says the device sent too much when saving is rate-limited', async () => {
    server.use(yearTransitionFails(429, 'rate_limited'));
    await openSettings();

    await user().click(toggle());

    expect(await screen.findByText('Too many attempts from this device.')).toBeVisible();
    expect(toggle()).toBeChecked();
  });

  it('keeps the choice when the save first renews the session', async () => {
    let tries = 0;
    server.use(
      http.put('/api/v1/users/me/year-transition', () =>
        ++tries === 1
          ? HttpResponse.json(problem(401, 'invalid_token'), { status: 401 })
          : new HttpResponse(null, { status: 204 }),
      ),
    );
    await openSettings();

    await user().click(toggle());

    await waitFor(() => {
      expect(toggle()).not.toBeChecked();
    });
    expect(tries).toBe(2);
  });

  it('signs nobody back in when the save lands after signing out', async () => {
    const save = hold();
    server.use(yearTransitionSaves(undefined, save.until), logoutSucceeds());
    await openSettings();

    await user().click(toggle());
    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }));
    await screen.findByRole('heading', { level: 1, name: 'Sign in to access your memories' });
    save.release();
    await advance(0);

    expect(
      screen.getByRole('heading', { level: 1, name: 'Sign in to access your memories' }),
    ).toBeVisible();
  });

  describe('in other tabs', () => {
    async function openIn(tab: Tabs) {
      const rendered = renderApp('/settings', { tabs: tab });
      await within(rendered.container).findByRole('radiogroup', { name: 'Theme' });
      return rendered;
    }

    it('follows the tab where it changed, reading it from the account', async () => {
      const tabs = sharedTabs();
      server.use(
        refreshSucceeds(),
        yearTransitionSaves(),
        profileAnswers({ storyYearTransitionEnabled: false }),
      );
      const here = await openIn(tabs.tab());
      const there = await openIn(tabs.tab());

      await user().click(toggle(here.container));

      await waitFor(() => {
        expect(toggle(there.container)).not.toBeChecked();
      });
    });

    it('signs nobody back in when the account answers after signing out', async () => {
      const tabs = sharedTabs();
      const read = hold();
      server.use(
        refreshSucceeds(),
        yearTransitionSaves(),
        logoutSucceeds(),
        profileAnswers({ storyYearTransitionEnabled: false }, read.until),
      );
      const here = await openIn(tabs.tab());
      const there = await openIn(tabs.tab());
      await user().click(toggle(here.container));
      await waitFor(() => {
        expect(toggle(here.container)).not.toBeChecked();
      });

      fireEvent.click(within(there.container).getByRole('button', { name: 'Sign out' }));
      await within(there.container).findByRole('heading', {
        level: 1,
        name: 'Sign in to access your memories',
      });
      read.release();
      await advance(0);

      expect(
        within(there.container).getByRole('heading', {
          level: 1,
          name: 'Sign in to access your memories',
        }),
      ).toBeVisible();
    });
  });
});

describe('the glass row', () => {
  const slider = (name: string, container: HTMLElement = document.body) =>
    within(container).getByRole('slider', { name });
  const chrome = (property: string) => root().style.getPropertyValue(property);

  it('starts on the default when the account never chose, and the chrome follows it', async () => {
    const { container } = await openSettings();

    expect(slider('Blur')).toHaveValue('10');
    expect(slider('Opacity')).toHaveValue('0.3');
    expect(slider('Opacity')).toHaveAttribute('aria-valuetext', '30%');
    expect(screen.getByText('10 px')).toBeVisible();
    expect(screen.getByText('30%')).toBeVisible();
    expect(chrome('--glass-blur')).toBe('10px');
    expect(chrome('--glass-opacity')).toBe('0.3');
    expect(screen.getByTestId('glass-preview')).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('shows the saved glass, and the chrome follows it', async () => {
    server.use(refreshSucceeds(sessionWith({ glass: { blur: 4, opacity: 0.85 } })));
    renderApp('/settings');
    await screen.findByRole('radiogroup', { name: 'Theme' });

    expect(slider('Blur')).toHaveValue('4');
    expect(slider('Opacity')).toHaveAttribute('aria-valuetext', '85%');
    expect(chrome('--glass-blur')).toBe('4px');
    expect(chrome('--glass-opacity')).toBe('0.85');
  });

  it('fills each track up to its value', async () => {
    server.use(refreshSucceeds(sessionWith({ glass: { blur: 12, opacity: 0.95 } })));
    renderApp('/settings');
    await screen.findByRole('radiogroup', { name: 'Theme' });

    expect(screen.getAllByTestId('slider-fill').map((fill) => fill.style.width)).toEqual([
      '50%',
      '100%',
    ]);
  });

  it('previews a drag on the chrome without saving', async () => {
    const saved: unknown[] = [];
    server.use(glassSaves((glass) => saved.push(glass)));
    await openSettings();

    fireEvent.change(slider('Blur'), { target: { value: '17' } });

    expect(chrome('--glass-blur')).toBe('17px');
    expect(slider('Blur')).toHaveValue('17');
    fireEvent.change(slider('Opacity'), { target: { value: '0.6' } });
    expect(chrome('--glass-opacity')).toBe('0.6');
    expect(chrome('--glass-blur')).toBe('17px');
    await advance(0);
    expect(saved).toEqual([]);
  });

  it('saves once on release, on the step', async () => {
    const saved: unknown[] = [];
    server.use(glassSaves((glass) => saved.push(glass)));
    await openSettings();

    slider('Opacity').focus();
    await user().keyboard('{ArrowRight}');

    await waitFor(() => {
      expect(saved).toEqual([{ blur: 10, opacity: 0.35 }]);
    });
    expect(chrome('--glass-opacity')).toBe('0.35');
    await waitFor(() => {
      expect(slider('Opacity')).toHaveAttribute('aria-valuetext', '35%');
    });
  });

  it('keeps the other value when one slider is released', async () => {
    const saved: unknown[] = [];
    server.use(
      refreshSucceeds(sessionWith({ glass: { blur: 4, opacity: 0.85 } })),
      glassSaves((glass) => saved.push(glass)),
    );
    renderApp('/settings');
    await screen.findByRole('radiogroup', { name: 'Theme' });

    slider('Blur').focus();
    await user().keyboard('{ArrowLeft}');

    await waitFor(() => {
      expect(saved).toEqual([{ blur: 3, opacity: 0.85 }]);
    });
    expect(chrome('--glass-blur')).toBe('3px');
  });

  it('holds the chosen value while saving, then keeps the saved one', async () => {
    const save = hold();
    server.use(glassSaves(undefined, save.until));
    await openSettings();

    slider('Blur').focus();
    await user().keyboard('{ArrowRight}');
    expect(chrome('--glass-blur')).toBe('11px');
    save.release();
    await advance(0);

    expect(chrome('--glass-blur')).toBe('11px');
    expect(slider('Blur')).toHaveValue('11');
  });

  it('keeps a newer drag when an earlier save lands', async () => {
    const save = hold();
    server.use(glassSaves(undefined, save.until));
    await openSettings();

    slider('Blur').focus();
    await user().keyboard('{ArrowRight}');
    fireEvent.change(slider('Blur'), { target: { value: '20' } });
    save.release();
    await advance(0);

    expect(chrome('--glass-blur')).toBe('20px');
  });

  it('resets to the default by saving nothing', async () => {
    const saved: unknown[] = [];
    server.use(
      refreshSucceeds(sessionWith({ glass: { blur: 4, opacity: 0.85 } })),
      glassSaves((glass) => saved.push(glass)),
    );
    renderApp('/settings');
    await screen.findByRole('radiogroup', { name: 'Theme' });

    await user().click(screen.getByRole('button', { name: 'Reset to default' }));

    await waitFor(() => {
      expect(saved).toEqual([null]);
    });
    expect(chrome('--glass-blur')).toBe('10px');
    expect(chrome('--glass-opacity')).toBe('0.3');
    expect(slider('Blur')).toHaveValue('10');
  });

  it('goes back to the saved glass and says so when saving fails', async () => {
    server.use(
      refreshSucceeds(sessionWith({ glass: { blur: 4, opacity: 0.85 } })),
      glassFails(500, 'internal'),
    );
    renderApp('/settings');
    await screen.findByRole('radiogroup', { name: 'Theme' });

    slider('Blur').focus();
    await user().keyboard('{ArrowRight}');

    expect(await screen.findByText("Couldn't save the glass. Try again.")).toBeVisible();
    expect(chrome('--glass-blur')).toBe('4px');
    expect(slider('Blur')).toHaveValue('4');
  });

  it('follows another tab, reading it from the account', async () => {
    const tabs = sharedTabs();
    server.use(
      refreshSucceeds(),
      glassSaves(),
      profileAnswers({ glass: { blur: 11, opacity: 0.3 } }),
    );
    const here = renderApp('/settings', { tabs: tabs.tab() });
    await within(here.container).findByRole('radiogroup', { name: 'Theme' });
    const there = renderApp('/settings', { tabs: tabs.tab() });
    await within(there.container).findByRole('radiogroup', { name: 'Theme' });

    slider('Blur', here.container).focus();
    await user().keyboard('{ArrowRight}');

    await waitFor(() => {
      expect(slider('Blur', there.container)).toHaveValue('11');
    });
  });

  it('is disabled with a note when the device reduces transparency', async () => {
    reduceTransparency();
    const { container } = await openSettings();

    expect(slider('Blur')).toBeDisabled();
    expect(slider('Opacity')).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Reset to default' })).toBeDisabled();
    expect(
      screen.getByText('Your device asks for less transparency, so the glass stays solid.'),
    ).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('says nothing about transparency when the device does not reduce it', async () => {
    await openSettings();

    expect(slider('Blur')).toBeEnabled();
    expect(
      screen.queryByText('Your device asks for less transparency, so the glass stays solid.'),
    ).toBeNull();
  });
});
