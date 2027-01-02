import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { http } from 'msw';
import { openAccount, signOutInSettings } from '../../test/account';
import { axeResults } from '../../test/axe';
import { motions } from '../../test/reduced-motion';
import { adminSession, logoutSucceeds, refreshSucceeds } from '../../test/handlers/auth';
import { everyoneHasMemories, hold } from '../../test/handlers/flashbacks';
import {
  glassFails,
  glassSaves,
  languageSaves,
  profileAnswers,
  sessionWith,
} from '../../test/handlers/profile';
import { perSchemeThemeColourTags, surfaceColour, themeColourTags } from '../../test/index-head';
import { paintsBlurhashes } from '../../test/canvas';
import { hiddenAnswers } from '../../test/handlers/hidden';
import { cover, library, libraryAnswers, shelf } from '../../test/handlers/library';
import { softDeletedAnswers } from '../../test/handlers/soft-deleted';
import { undatedAnswers } from '../../test/handlers/undated';
import { renderApp } from '../../test/render-app';
import { server } from '../../test/server';
import { sharedTabs } from '../../test/tabs';
import { advance, user } from '../../test/time';
import { homeHeading } from '../../test/home';
import { reduceTransparency } from '../../test/reduced-transparency';

async function openSettings(
  options?: Parameters<typeof renderApp>[1],
  session?: Parameters<typeof refreshSucceeds>[0],
) {
  server.use(refreshSucceeds(session));
  const rendered = renderApp('/settings', options);
  const themes = await within(rendered.container).findByRole('radiogroup', { name: 'Theme' });
  return { ...rendered, theme: (name: string) => within(themes).getByRole('radio', { name }) };
}

const root = () => document.documentElement;

describe('the headline', () => {
  const at = (hour: number) => {
    vi.setSystemTime(new Date(2026, 11, 14, hour, 30));
  };

  it.each([
    [5, 'Good morning, mira'],
    [11, 'Good morning, mira'],
    [12, 'Good afternoon, mira'],
    [17, 'Good afternoon, mira'],
    [18, 'Good evening, mira'],
    [4, 'Good evening, mira'],
  ])('greets at %i:30 with %s, keeping Settings as the page heading', async (hour, greeting) => {
    at(hour);
    const { container } = await openSettings();

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent(/^Settings$/);
    expect(screen.getByText(greeting)).toHaveAttribute('aria-hidden', 'true');
    expect(screen.getByText(greeting)).toHaveClass('text-headline');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it.each([
    [8, 'Guten Morgen, mira'],
    [14, 'Guten Tag, mira'],
    [21, 'Guten Abend, mira'],
  ])('greets in German at %i:30 with %s', async (hour, greeting) => {
    at(hour);
    server.use(refreshSucceeds());
    renderApp('/settings', { browser: ['de'] });

    expect(await screen.findByText(greeting)).toBeVisible();
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent(/^Einstellungen$/);
  });

  it('has no top bar', async () => {
    await openSettings();

    expect(screen.queryByRole('banner')).toBeNull();
  });
});

describe('the library stacks', () => {
  const stacks = () =>
    within(within(screen.getByRole('main')).getByRole('list'))
      .getAllByRole('link')
      .map((link) => link.getAttribute('aria-label'));
  const stack = (name: RegExp) => screen.getByRole('link', { name });

  it('lead with Hidden, Removed and Undated, each with its count', async () => {
    server.use(
      libraryAnswers(() => library({ hidden: shelf(2), removed: shelf(1234), undated: shelf(0) })),
    );
    const { container } = await openSettings();

    await waitFor(() => {
      expect(stacks()).toEqual(['Hidden, 2', 'Removed, 1,234', 'Undated, 0']);
    });
    expect(stack(/^Hidden/)).toHaveAttribute('href', '/hidden');
    expect(stack(/^Removed/)).toHaveAttribute('href', '/removed');
    expect(stack(/^Undated/)).toHaveAttribute('href', '/undated');
    expect(stack(/^Removed/)).toHaveTextContent(/^Removed 1,234$/);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('draw a shelf with nothing in it as empty, and one with memories not', async () => {
    server.use(
      libraryAnswers(() =>
        library({ hidden: shelf(2, { covers: [cover('h1')] }), undated: shelf(0) }),
      ),
    );
    await openSettings();

    await waitFor(() => {
      expect(stacks()).toEqual(['Hidden, 2', 'Removed, 0', 'Undated, 0']);
    });
    expect(stack(/^Undated/).querySelector('[data-empty]')).not.toBeNull();
    expect(stack(/^Hidden/).querySelector('[data-empty]')).toBeNull();
  });

  it('show no count, no badge and no empty shelf until the library arrives', async () => {
    const read = hold();
    server.use(
      libraryAnswers(async () => {
        await read.until;
        return library({ hidden: shelf(3) });
      }),
    );
    await openSettings();

    expect(stack(/^Hidden/)).toHaveTextContent(/^Hidden$/);
    expect(stacks()).toEqual(['Hidden', 'Removed', 'Undated']);
    expect(screen.getByRole('main').querySelector('.badge')).toBeNull();
    expect(screen.getByRole('main').querySelector('[data-empty]')).toBeNull();
    read.release();

    await waitFor(() => {
      expect(stack(/^Hidden/)).toHaveTextContent(/^Hidden 3$/);
    });
  });

  it('badge Removed and Undated exactly when something new arrived', async () => {
    server.use(
      libraryAnswers(() =>
        library({ hidden: shelf(1), removed: shelf(2, { new: true }), undated: shelf(3) }),
      ),
    );
    await openSettings();

    await waitFor(() => {
      expect(stacks()).toEqual(['Hidden, 1', 'Removed, 2, new', 'Undated, 3']);
    });
    expect(stack(/^Removed/).querySelector('.badge')).not.toBeNull();
    expect(stack(/^Undated/).querySelector('.badge')).toBeNull();
    expect(stack(/^Hidden/).querySelector('.badge')).toBeNull();
  });

  it('stack up to three covers, blurring Hidden', async () => {
    paintsBlurhashes();
    server.use(
      libraryAnswers(() =>
        library({
          hidden: shelf(4, { covers: [cover('h1'), cover('h2'), cover('h3'), cover('h4')] }),
          removed: shelf(1, { covers: [cover('r1')] }),
          undated: shelf(1, {
            covers: [cover('u1', { thumbnail: null, blurhash: 'LEHV6nWB2yk8pyo0adR*.7kCMdnj' })],
          }),
        }),
      ),
    );
    await openSettings();

    await waitFor(() => {
      expect(stack(/^Hidden/).querySelectorAll('img')).toHaveLength(3);
    });
    const hidden = [...stack(/^Hidden/).querySelectorAll('img')];
    expect(hidden.map((image) => image.getAttribute('src'))).toEqual([
      '/api/v1/assets/h1/proxies/thumbnail',
      '/api/v1/assets/h2/proxies/thumbnail',
      '/api/v1/assets/h3/proxies/thumbnail',
    ]);
    for (const image of hidden) expect(image).toHaveClass('blur-md');
    expect(stack(/^Removed/).querySelector('img')).not.toHaveClass('blur-md');
    expect(stack(/^Undated/).querySelector('img')).toBeNull();
    expect(stack(/^Undated/).querySelector('canvas')).not.toBeNull();
  });

  it('ring only the front cover under keyboard focus', async () => {
    server.use(
      libraryAnswers(() =>
        library({ hidden: shelf(3, { covers: [cover('h1'), cover('h2'), cover('h3')] }) }),
      ),
    );
    await openSettings();
    await waitFor(() => {
      expect(stack(/^Hidden/).querySelectorAll('img')).toHaveLength(3);
    });
    const ringed = () =>
      [...stack(/^Hidden/).querySelectorAll('.rounded-field')].map((layer) =>
        layer.classList.contains('focus-ring'),
      );
    expect(ringed()).toEqual([false, false, false]);

    stack(/^Removed/).focus();
    await user().keyboard('{Shift>}{Tab}{/Shift}');

    expect(stack(/^Hidden/)).toHaveFocus();
    expect(ringed()).toEqual([true, false, false]);
  });

  it('show one plain tile for an empty list', async () => {
    await openSettings();

    const tiles = stack(/^Removed/).querySelectorAll('.rounded-field');
    expect(tiles).toHaveLength(1);
    expect(tiles[0]?.childElementCount).toBe(0);
  });

  const noMemories = () => ({ items: [], next: null });
  const removedAnswers = () => softDeletedAnswers(noMemories);

  it.each([
    [/^Hidden/, 'Hidden memories', hiddenAnswers(noMemories)],
    [/^Removed/, 'Removed memories', removedAnswers()],
    [/^Undated/, 'Undated', undatedAnswers(noMemories)],
  ])('open their list', async (name, title, answers) => {
    server.use(answers);
    await openSettings();

    fireEvent.click(stack(name));

    expect(await screen.findByRole('heading', { level: 1, name: title })).toBeVisible();
  });

  it('read afresh when Settings opens again, never showing the last visit’s stacks', async () => {
    const second = hold();
    let reads = 0;
    server.use(
      libraryAnswers(async () => {
        reads++;
        if (reads > 1) await second.until;
        return library({ removed: shelf(1, { new: true }) });
      }),
      removedAnswers(),
    );
    await openSettings();
    await waitFor(() => {
      expect(stack(/^Removed/)).toHaveAccessibleName('Removed, 1, new');
    });

    fireEvent.click(stack(/^Removed/));
    await screen.findByRole('heading', { level: 1, name: 'Removed memories' });
    fireEvent.click(screen.getByRole('button', { name: 'Back' }));

    await waitFor(() => {
      expect(reads).toBe(2);
    });
    expect(stack(/^Removed/)).toHaveAccessibleName('Removed');
    second.release();
    await waitFor(() => {
      expect(stack(/^Removed/)).toHaveAccessibleName('Removed, 1, new');
    });
  });

  it('stop reading the library when Settings is left before it arrives', async () => {
    const aborted: boolean[] = [];
    server.use(
      http.get('/api/v1/library', ({ request }) => {
        request.signal.addEventListener('abort', () => aborted.push(true));
        return new Promise<Response>(() => undefined);
      }),
    );
    await openSettings();

    fireEvent.click(screen.getByRole('link', { name: 'Today' }));

    await waitFor(() => {
      expect(aborted).toEqual([true]);
    });
  });

  it('come back without the badge once its list was opened', async () => {
    let reads = 0;
    server.use(
      libraryAnswers(() => library({ removed: shelf(1, { new: reads++ === 0 }) })),
      removedAnswers(),
    );
    await openSettings();
    await waitFor(() => {
      expect(stack(/^Removed/)).toHaveAccessibleName('Removed, 1, new');
    });

    fireEvent.click(stack(/^Removed/));
    await screen.findByRole('heading', { level: 1, name: 'Removed memories' });
    fireEvent.click(screen.getByRole('button', { name: 'Back' }));

    await waitFor(() => {
      expect(stack(/^Removed/)).toHaveAccessibleName('Removed, 1');
    });
    expect(reads).toBe(2);
  });
});

describe('the appearance band', () => {
  it('holds the theme, Language and the way to Animations, under its heading', async () => {
    const { container } = await openSettings();

    const band = screen.getByRole('region', { name: 'Appearance' });
    expect(within(band).getByRole('radiogroup', { name: 'Theme' })).toBeVisible();
    expect(within(band).getByRole('combobox', { name: 'Language' })).toHaveDisplayValue(
      'System (English)',
    );
    expect(within(band).getByRole('link', { name: 'Animations' })).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('shows the chosen language on the Language row, for the eye only', async () => {
    await openSettings();
    const band = screen.getByRole('region', { name: 'Appearance' });

    const shown = within(band).getByText('System (English)', { selector: 'span' });

    expect(shown).toBeVisible();
    expect(shown).toHaveAttribute('aria-hidden', 'true');
  });
});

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

  it('is saved once when a screen reader changes it, with no key or pointer', async () => {
    const { theme } = await openSettings();
    const store = vi.spyOn(Storage.prototype, 'setItem');

    fireEvent.click(theme('Dark'));
    await advance(0);

    expect(store.mock.calls).toEqual([['anichron.theme', 'dark']]);
    expect(theme('Dark')).toBeChecked();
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
    await screen.findByRole('link', { name: 'Hidden, 0' });
    const keyboard = user();
    for (const stack of ['Hidden, 0', 'Removed, 0', 'Undated, 0']) {
      await keyboard.tab();
      expect(screen.getByRole('link', { name: stack })).toHaveFocus();
    }
    await keyboard.tab();
    expect(theme('System')).toHaveFocus();

    await keyboard.keyboard('{ArrowRight}');

    expect(theme('Light')).toBeChecked();
    expect(root()).toHaveAttribute('data-theme', 'light');
  });

  it('slides its knob to the chosen option, starting in place', async () => {
    const { theme } = await openSettings();
    const knob = () => screen.getByTestId('segment-knob');
    expect(knob()).toHaveStyle({ width: '33.333333333333336%', transform: 'translateX(0%)' });

    fireEvent.click(theme('Dark'));

    expect(knob()).toHaveStyle({ transform: 'translateX(200%)' });
    expect(knob()).toHaveClass('duration-(--duration-base)');
    expect(theme('Dark')).toBeChecked();
    expect(theme('System')).not.toBeChecked();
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

describe('the language choice', () => {
  it('is saved once when a screen reader changes it, with no key or pointer', async () => {
    const saved: unknown[] = [];
    server.use(languageSaves((language) => saved.push(language)));
    await openSettings();
    const select = screen.getByRole('combobox', { name: 'Language' });

    fireEvent.input(select, { target: { value: 'de' } });
    fireEvent.change(select);
    await advance(0);

    expect(await screen.findByRole('combobox', { name: 'Sprache' })).toHaveValue('de');
    expect(saved).toEqual(['de']);
  });
});

describe('the account button', () => {
  it('sits in the bottom bar on Settings, where the return button sits elsewhere', async () => {
    const { container } = await openSettings();

    const bar = within(screen.getByRole('navigation'));
    expect(bar.getByRole('button', { name: 'Account' })).toBeVisible();
    expect(bar.queryByRole('button', { name: 'Back' })).toBeNull();
    expect(screen.getByRole('navigation')).toHaveAttribute('data-slot');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('opens the account at the bottom, with a close button, Change password and Sign out', async () => {
    await openSettings();

    const account = openAccount();

    expect(account.getByRole('heading', { name: 'Account' })).toBeVisible();
    expect(account.getAllByRole('link').map((link) => link.textContent)).toEqual([
      'Change password',
    ]);
    expect(account.getByRole('link', { name: 'Change password' })).toHaveAttribute(
      'href',
      '/settings/password',
    );
    expect(
      account
        .getAllByRole('button')
        .map((button) => button.getAttribute('aria-label') ?? button.textContent),
    ).toEqual(['Close', 'Sign out']);
    expect(account.getByRole('button', { name: 'Sign out' })).toHaveClass('text-danger');
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it.each(motions)('closes with its close button under %s', async (_, motion) => {
    motion();
    await openSettings();
    const account = openAccount();

    fireEvent.click(account.getByRole('button', { name: 'Close' }));

    expect(screen.queryByRole('dialog', { name: 'Account' })).toBeNull();
    expect(screen.getByRole('button', { name: 'Account' })).toBeVisible();
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it('closes on a tap outside it', async () => {
    await openSettings();
    openAccount();
    await advance(500);

    await user().click(document.body);

    expect(screen.queryByRole('dialog', { name: 'Account' })).toBeNull();
  });

  it('changes the password', async () => {
    await openSettings();

    await user().click(openAccount().getByRole('link', { name: 'Change password' }));

    expect(await screen.findByRole('heading', { level: 1, name: 'Change password' })).toBeVisible();
    expect(screen.queryByRole('dialog', { name: 'Account' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Account' })).toBeNull();
  });

  it('is purely personal for an admin, with no admin actions', async () => {
    server.use(refreshSucceeds(adminSession));
    renderApp('/settings');
    await screen.findByRole('button', { name: 'Account' });

    const account = openAccount();

    expect(account.getAllByRole('link').map((link) => link.textContent)).toEqual([
      'Change password',
    ]);
    expect(screen.queryByText('Admin')).toBeNull();
  });

  it('signs out at once, without asking first', async () => {
    let logouts = 0;
    server.use(logoutSucceeds(() => logouts++));
    const { router } = await openSettings();

    signOutInSettings();

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Sign in to access your memories' }),
    ).toBeVisible();
    expect(router.state.location.pathname).toBe('/login');
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(logouts).toBe(1);
  });
});

describe('the install hint', () => {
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

  const hint = 'Add Anichron to your Home Screen';
  const row = () => screen.queryByRole('button', { name: hint });
  const tapRow = () => user().click(getRow());
  const dialog = () => screen.queryByRole('dialog', { name: 'Install the app' });
  const getDialog = () => screen.getByRole('dialog', { name: 'Install the app' });
  const getRow = () => screen.getByRole('button', { name: hint });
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

  it('is one line of text at the end of the page, with no icon', async () => {
    browsingOn(iPhone);
    await openSettings();

    expect(getRow()).toHaveTextContent(/^Add Anichron to your Home Screen$/);
    expect(getRow().querySelector('svg')).toBeNull();
    expect(screen.getByRole('main').lastElementChild).toContainElement(getRow());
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

  it.each(motions)('settles closed under %s', async (_, motion) => {
    motion();
    browsingOn(iPhone);
    await openSettings();
    await tapRow();

    await user().click(within(getDialog()).getByRole('button', { name: 'Close' }));

    expect(dialog()).toBeNull();
    expect(row()).toBeVisible();
    expect(await axeResults(document.body)).toHaveNoViolations();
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
    fireEvent.click(await screen.findByRole('button', { name: hint }));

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

describe('the animations row', () => {
  const row = (summary: string) =>
    screen.getByRole('link', { name: 'Animations', description: summary });

  it('says the animations are on and leads to their page, in place of the year switch', async () => {
    const { container, router } = await openSettings();

    expect(row('On')).toHaveAttribute('href', '/settings/animations');
    expect(screen.queryByRole('switch')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();

    fireEvent.click(row('On'));

    expect(await screen.findByRole('heading', { level: 1, name: 'Animations' })).toBeVisible();
    expect(router.state.location.pathname).toBe('/settings/animations');
  });

  it('says they are off when the account has every animation off', async () => {
    server.use(
      refreshSucceeds(
        sessionWith({
          storyReactionsEnabled: false,
          storyYearChangeEnabled: false,
        }),
      ),
    );
    renderApp('/settings');
    await screen.findByRole('radiogroup', { name: 'Theme' });

    expect(row('Off')).toBeVisible();
  });

  it.each([
    { storyReactionsEnabled: false, storyYearChangeEnabled: true },
    { storyReactionsEnabled: true, storyYearChangeEnabled: false },
  ])('says some are on when the account has only some on: %o', async (choices) => {
    server.use(refreshSucceeds(sessionWith(choices)));
    renderApp('/settings');
    await screen.findByRole('radiogroup', { name: 'Theme' });

    expect(row('Some on')).toBeVisible();
  });
});

describe('the glass row', () => {
  const slider = (name: string, container: HTMLElement = document.body) =>
    within(container).getByRole('slider', { name });
  const chrome = (property: string) => root().style.getPropertyValue(property);
  const thumbOf = (name: string) => slider(name).parentElement?.parentElement as HTMLElement;
  const trackOf = (name: string) => thumbOf(name).parentElement as HTMLElement;
  const at = (clientX: number, clientY = 200) => ({ clientX, clientY, pointerId: 1 });

  async function openGlass(options?: Parameters<typeof renderApp>[1]) {
    const saved: unknown[] = [];
    server.use(glassSaves((glass) => saved.push(glass)));
    await openSettings(options, sessionWith({ glass: { blur: 10, opacity: 0.3 } }));
    for (const name of ['Blur', 'Opacity'])
      vi.spyOn(trackOf(name), 'getBoundingClientRect').mockReturnValue(
        DOMRect.fromRect({ x: 20, width: 240, height: 44 }),
      );
    return saved;
  }

  it('starts on the default when the account never chose, and the chrome follows it', async () => {
    const { container } = await openSettings();

    expect(slider('Blur')).toHaveValue('2');
    expect(slider('Opacity')).toHaveValue('0.65');
    expect(slider('Opacity')).toHaveAttribute('aria-valuetext', '65%');
    expect(screen.getByText('2 px')).toBeVisible();
    expect(screen.getByText('65%')).toBeVisible();
    expect(chrome('--glass-blur')).toBe('2px');
    expect(chrome('--glass-opacity')).toBe('0.65');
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
    const saved = await openGlass();

    fireEvent.pointerDown(thumbOf('Blur'), at(120));
    fireEvent.pointerMove(thumbOf('Blur'), at(190));

    expect(chrome('--glass-blur')).toBe('17px');
    expect(chrome('--glass-opacity')).toBe('0.3');
    expect(slider('Blur')).toHaveValue('17');
    await advance(0);
    expect(saved).toEqual([]);
  });

  it('saves each step of a screen reader once, though it presses no key', async () => {
    const saved = await openGlass();

    fireEvent.input(slider('Blur'), { target: { value: '11' } });
    fireEvent.change(slider('Blur'));
    expect(chrome('--glass-blur')).toBe('11px');
    await waitFor(() => {
      expect(saved).toEqual([{ blur: 11, opacity: 0.3 }]);
    });
    fireEvent.input(slider('Opacity'), { target: { value: '0.35' } });
    fireEvent.change(slider('Opacity'));
    await advance(0);

    expect(saved).toEqual([
      { blur: 11, opacity: 0.3 },
      { blur: 11, opacity: 0.35 },
    ]);
    expect(slider('Blur')).toHaveValue('11');
    expect(slider('Opacity')).toHaveAttribute('aria-valuetext', '35%');
    expect(thumbOf('Blur')).not.toHaveAttribute('data-dragging');
  });

  it('saves once on release, on the step', async () => {
    const saved = await openGlass();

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

  describe('under a finger', () => {
    it('follows a sideways drag of the thumb and saves once on release', async () => {
      const saved = await openGlass();
      const thumb = thumbOf('Blur');
      const capture = vi.spyOn(thumb, 'setPointerCapture');

      fireEvent.pointerDown(thumb, at(120));
      expect(capture).toHaveBeenCalledWith(1);
      fireEvent.pointerMove(thumb, at(150, 204));
      expect(slider('Blur')).toHaveValue('13');
      expect(chrome('--glass-blur')).toBe('13px');
      expect(thumb).toHaveAttribute('data-dragging');
      fireEvent.pointerMove(thumb, at(100, 260));
      expect(slider('Blur')).toHaveValue('8');
      await advance(0);
      expect(saved).toEqual([]);
      fireEvent.pointerUp(thumb, at(100, 260));

      expect(thumb).not.toHaveAttribute('data-dragging');
      expect(slider('Blur')).toHaveFocus();
      await waitFor(() => {
        expect(saved).toEqual([{ blur: 8, opacity: 0.3 }]);
      });
      fireEvent.pointerMove(thumb, at(200));
      expect(slider('Blur')).toHaveValue('8');
    });

    it.each([
      [-500, '0'],
      [900, '24'],
    ])('stops at the end of the track when dragged to %i', async (x, value) => {
      await openGlass();

      fireEvent.pointerDown(thumbOf('Blur'), at(120));
      fireEvent.pointerMove(thumbOf('Blur'), at(x));

      expect(slider('Blur')).toHaveValue(value);
    });

    it('changes nothing on a tap or a drag on the track', async () => {
      const saved = await openGlass();
      const track = trackOf('Blur');

      fireEvent.pointerDown(track, at(220));
      fireEvent.mouseDown(track, at(220));
      fireEvent.touchStart(track, { changedTouches: [{ identifier: 1, ...at(220) }] });
      fireEvent.pointerMove(track, at(60));
      fireEvent.pointerUp(track, at(60));
      fireEvent.mouseUp(track, at(60));
      await advance(0);

      expect(slider('Blur')).toHaveValue('10');
      expect(saved).toEqual([]);
      expect(track.style.touchAction).toBe('');
    });

    it('leaves a swipe up or down on the thumb to the page', async () => {
      const saved = await openGlass();
      const thumb = thumbOf('Blur');
      expect(thumb.style.touchAction).toBe('pan-y');

      fireEvent.pointerDown(thumb, at(120));
      fireEvent.pointerMove(thumb, at(129, 205));
      expect(slider('Blur')).toHaveValue('10');
      fireEvent.pointerMove(thumb, at(129, 212));
      fireEvent.pointerMove(thumb, at(200, 212));
      fireEvent.pointerCancel(thumb, at(200, 212));
      await advance(0);

      expect(slider('Blur')).toHaveValue('10');
      expect(slider('Blur')).not.toHaveFocus();
      expect(saved).toEqual([]);
    });

    it('forgets a thumb whose touch the browser took for scrolling', async () => {
      await openGlass();
      const thumb = thumbOf('Blur');

      fireEvent.pointerDown(thumb, at(120));
      fireEvent.pointerCancel(thumb, at(120));
      fireEvent.pointerMove(thumb, at(200));

      expect(slider('Blur')).toHaveValue('10');
      expect(slider('Blur')).not.toHaveFocus();
    });

    it.each([
      ['takes the touch for scrolling', fireEvent.pointerCancel],
      ['loses the pointer', fireEvent.lostPointerCapture],
    ])('goes back to where a drag began when the browser %s', async (_, interrupt) => {
      const saved = await openGlass();
      const thumb = thumbOf('Blur');

      fireEvent.pointerDown(thumb, at(120));
      fireEvent.pointerMove(thumb, at(150));
      interrupt(thumb, at(150));

      expect(thumb).not.toHaveAttribute('data-dragging');
      expect(slider('Blur')).toHaveValue('10');
      expect(chrome('--glass-blur')).toBe('10px');
      await advance(0);
      expect(saved).toEqual([]);
      fireEvent.pointerMove(thumb, at(200));
      expect(slider('Blur')).toHaveValue('10');
    });

    it('saves the next drag after a cancelled one', async () => {
      const saved = await openGlass();
      const thumb = thumbOf('Blur');

      fireEvent.pointerDown(thumb, at(120));
      fireEvent.pointerMove(thumb, at(150));
      fireEvent.pointerCancel(thumb, at(150));
      fireEvent.pointerDown(thumb, at(120));
      fireEvent.pointerMove(thumb, at(140));
      fireEvent.pointerUp(thumb, at(140));

      await waitFor(() => {
        expect(saved).toEqual([{ blur: 12, opacity: 0.3 }]);
      });
    });

    it('goes back to a value still being saved when the browser cancels a drag', async () => {
      const save = hold();
      await openGlass();
      server.use(glassSaves(undefined, save.until));
      const thumb = thumbOf('Blur');

      slider('Blur').focus();
      await user().keyboard('{ArrowRight}');
      fireEvent.pointerDown(thumb, at(130));
      fireEvent.pointerMove(thumb, at(180));
      expect(slider('Blur')).toHaveValue('16');
      fireEvent.pointerCancel(thumb, at(180));

      expect(slider('Blur')).toHaveValue('11');
      expect(chrome('--glass-blur')).toBe('11px');
      save.release();
      await advance(0);
      expect(slider('Blur')).toHaveValue('11');
    });

    it('keeps a drag of one slider out of what the other does', async () => {
      const saved = await openGlass();
      const blur = thumbOf('Blur');
      const opacity = thumbOf('Opacity');
      const second = (clientX: number) => ({ ...at(clientX), pointerId: 2 });
      vi.spyOn(opacity, 'setPointerCapture').mockReturnValue();

      fireEvent.pointerDown(blur, at(120));
      fireEvent.pointerMove(blur, at(170));
      fireEvent.pointerDown(opacity, second(80));
      fireEvent.pointerMove(opacity, second(140));
      expect(slider('Opacity')).toHaveAttribute('aria-valuetext', '50%');
      fireEvent.pointerCancel(opacity, second(140));
      expect(slider('Opacity')).toHaveAttribute('aria-valuetext', '30%');
      expect(slider('Blur')).toHaveValue('15');

      fireEvent.pointerDown(opacity, second(80));
      fireEvent.pointerMove(opacity, second(140));
      fireEvent.pointerUp(opacity, second(140));
      expect(slider('Blur')).toHaveValue('15');
      expect(slider('Opacity')).toHaveAttribute('aria-valuetext', '50%');
      fireEvent.pointerCancel(blur, at(170));
      await advance(0);

      expect(slider('Blur')).toHaveValue('10');
      expect(slider('Opacity')).toHaveAttribute('aria-valuetext', '50%');
      expect(saved).toEqual([{ blur: 10, opacity: 0.5 }]);
    });

    it.each([
      ['drag', 150],
      ['touch that never became a drag', 120],
    ])('still follows another tab after a reset and a cancelled %s', async (_, x) => {
      const tabs = sharedTabs();
      const saved = await openGlass({ tabs: tabs.tab() });
      server.use(profileAnswers({ glass: { blur: 4, opacity: 0.85 } }));
      const thumb = thumbOf('Blur');
      slider('Blur').focus();
      await user().keyboard('{ArrowRight}');
      await user().click(screen.getByRole('button', { name: 'Reset to default' }));
      await waitFor(() => {
        expect(saved).toEqual([{ blur: 11, opacity: 0.3 }, null]);
      });

      fireEvent.pointerDown(thumb, at(120));
      fireEvent.pointerMove(thumb, at(x));
      fireEvent.pointerCancel(thumb, at(x));
      expect(slider('Blur')).toHaveValue('2');
      tabs.tab().announce('settings-changed');

      await waitFor(() => {
        expect(slider('Blur')).toHaveValue('4');
      });
      expect(chrome('--glass-opacity')).toBe('0.85');
      expect(saved).toHaveLength(2);
    });

    it('focuses on a press of the thumb, and saves nothing', async () => {
      const saved = await openGlass();
      const thumb = thumbOf('Blur');

      fireEvent.touchStart(thumb, { changedTouches: [{ identifier: 1, ...at(120) }] });
      fireEvent.touchEnd(thumb, { changedTouches: [{ identifier: 1, ...at(120) }] });
      fireEvent.pointerDown(thumb, at(120));
      expect(fireEvent.mouseDown(thumb, at(120))).toBe(false);
      expect(thumb).not.toHaveAttribute('data-dragging');
      fireEvent.pointerUp(thumb, at(120));
      fireEvent.mouseUp(thumb, at(120));
      await advance(0);

      expect(slider('Blur')).toHaveFocus();
      expect(slider('Blur')).toHaveValue('10');
      expect(saved).toEqual([]);
    });

    it('follows only the finger that started the drag', async () => {
      await openGlass();
      const thumb = thumbOf('Blur');
      const second = { ...at(240), pointerId: 2 };

      fireEvent.pointerDown(thumb, at(120));
      fireEvent.pointerDown(thumb, second);
      fireEvent.pointerMove(thumb, { ...second, clientX: 20 });
      expect(slider('Blur')).toHaveValue('10');
      fireEvent.pointerUp(thumb, second);
      expect(slider('Blur')).not.toHaveFocus();
      fireEvent.pointerCancel(thumb, second);
      fireEvent.pointerMove(thumb, at(150));

      expect(slider('Blur')).toHaveValue('13');
    });

    it.each([
      ['another button', { button: 2 }],
      ['a Control-click', { ctrlKey: true }],
    ])('ignores %s on the thumb', async (_, how) => {
      await openGlass();
      const thumb = thumbOf('Blur');

      fireEvent.pointerDown(thumb, { ...at(120), ...how });
      fireEvent.pointerMove(thumb, at(150));

      expect(slider('Blur')).toHaveValue('10');
    });

    it('stays put when it is disabled', async () => {
      reduceTransparency();
      await openGlass();
      const thumb = thumbOf('Blur');

      fireEvent.pointerDown(thumb, at(120));
      fireEvent.pointerMove(thumb, at(150));
      fireEvent.pointerUp(thumb, at(150));

      expect(slider('Blur')).toHaveValue('10');
      expect(thumb).not.toHaveAttribute('data-dragging');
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
    expect(chrome('--glass-blur')).toBe('3px');
    save.release();
    await advance(0);

    expect(chrome('--glass-blur')).toBe('3px');
    expect(slider('Blur')).toHaveValue('3');
  });

  it('keeps a newer drag when an earlier save lands', async () => {
    const save = hold();
    await openGlass();
    server.use(glassSaves(undefined, save.until));

    slider('Blur').focus();
    await user().keyboard('{ArrowRight}');
    fireEvent.pointerDown(thumbOf('Blur'), at(130));
    fireEvent.pointerMove(thumbOf('Blur'), at(220));
    save.release();
    await advance(0);

    expect(chrome('--glass-blur')).toBe('20px');
  });

  it('keeps a newer choice still being saved when an earlier save lands', async () => {
    const first = hold();
    const second = hold();
    await openSettings();
    slider('Blur').focus();

    server.use(glassSaves(undefined, first.until));
    await user().keyboard('{ArrowRight}');
    await advance(0);
    server.use(glassSaves(undefined, second.until));
    await user().keyboard('{ArrowRight}');
    await advance(0);
    first.release();
    await advance(0);
    expect(slider('Blur')).toHaveValue('4');
    second.release();
    await advance(0);

    expect(slider('Blur')).toHaveValue('4');
    expect(chrome('--glass-blur')).toBe('4px');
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
    expect(chrome('--glass-blur')).toBe('2px');
    expect(chrome('--glass-opacity')).toBe('0.65');
    expect(slider('Blur')).toHaveValue('2');
  });

  it('shows the default from the press on, while the reset is still being saved', async () => {
    const save = hold();
    await openGlass();
    server.use(glassSaves(undefined, save.until));

    await user().click(screen.getByRole('button', { name: 'Reset to default' }));

    expect(slider('Blur')).toHaveValue('2');
    expect(chrome('--glass-blur')).toBe('2px');
    expect(chrome('--glass-opacity')).toBe('0.65');
    save.release();
    await advance(0);
    expect(slider('Blur')).toHaveValue('2');
  });

  it('resets a slider still being dragged too', async () => {
    const saved = await openGlass();

    fireEvent.pointerDown(thumbOf('Blur'), at(120));
    fireEvent.pointerMove(thumbOf('Blur'), at(170));
    expect(slider('Blur')).toHaveValue('15');
    fireEvent.click(screen.getByRole('button', { name: 'Reset to default' }));
    await advance(0);

    expect(slider('Blur')).toHaveValue('2');
    expect(chrome('--glass-blur')).toBe('2px');
    expect(saved).toEqual([null]);
  });

  it('resets in the accent that reads on the backdrop', async () => {
    await openSettings();

    const reset = screen.getByRole('button', { name: 'Reset to default' });
    expect(reset).toHaveClass('text-accent-on-backdrop');
    expect(reset).not.toHaveClass('text-accent');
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
      profileAnswers({ glass: { blur: 3, opacity: 0.65 } }),
    );
    const here = renderApp('/settings', { tabs: tabs.tab() });
    await within(here.container).findByRole('radiogroup', { name: 'Theme' });
    const there = renderApp('/settings', { tabs: tabs.tab() });
    await within(there.container).findByRole('radiogroup', { name: 'Theme' });

    slider('Blur', here.container).focus();
    await user().keyboard('{ArrowRight}');

    await waitFor(() => {
      expect(slider('Blur', there.container)).toHaveValue('3');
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
