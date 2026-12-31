import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import type { Tabs } from '../../api/tabs';
import { signOutInSettings } from '../../test/account';
import { axeResults } from '../../test/axe';
import { logoutSucceeds, problem, refreshSucceeds } from '../../test/handlers/auth';
import { hold } from '../../test/handlers/flashbacks';
import {
  profileAnswers,
  reactionsFails,
  reactionsSaves,
  sessionIn,
  sessionWith,
  yearChangeFails,
  yearChangeSaves,
} from '../../test/handlers/profile';
import { reduceMotion } from '../../test/reduced-motion';
import { renderApp } from '../../test/render-app';
import { server } from '../../test/server';
import { sharedTabs } from '../../test/tabs';
import { advance, user } from '../../test/time';

const shoveMilliseconds = 300;
const finishedFrame = 16;
const burstMilliseconds = 550;

async function openAnimations() {
  server.use(refreshSucceeds());
  const rendered = renderApp('/settings/animations');
  await screen.findByRole('heading', { level: 1, name: 'Animations' });
  return rendered;
}

const toggle = (container: HTMLElement = document.body) =>
  within(container).getByRole('switch', { name: 'Year change' });
const replay = () => screen.getByRole('button', { name: 'Replay the year change' });
const preview = () => screen.getByTestId('animation-preview');
const leaving = () => preview().querySelector<HTMLElement>('[inert][data-direction]');
const shownFrame = () => [...preview().querySelectorAll<HTMLElement>('[data-frame]')].at(-1);

describe('the animations page', () => {
  it('belongs to Settings, with the preview over its sample picture and nothing played on open', async () => {
    const { container } = await openAnimations();

    expect(screen.getAllByRole('switch')).toEqual([
      toggle(),
      screen.getByRole('switch', { name: 'Star, like and hide' }),
    ]);
    expect(screen.getAllByRole('button', { name: /^Replay/ })).toHaveLength(2);
    expect(screen.getByRole('link', { name: 'Settings', current: 'page' })).toBeVisible();
    expect(screen.getByRole('button', { name: 'Back' })).toBeVisible();
    expect(preview()).toHaveAttribute('aria-hidden', 'true');
    expect(preview().querySelectorAll('img')).toHaveLength(1);
    expect(shownFrame()).toHaveTextContent(/^Year A$/);
    expect(leaving()).toBeNull();
    expect(screen.queryByText(/less motion/)).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('pushes the next frame in when the year change is turned on, as the story does', async () => {
    const saved: boolean[] = [];
    server.use(
      refreshSucceeds(sessionWith({ storyYearChangeEnabled: false })),
      yearChangeSaves((enabled) => saved.push(enabled)),
    );
    renderApp('/settings/animations');
    await screen.findByRole('heading', { level: 1, name: 'Animations' });

    await user().click(toggle());

    expect(leaving()).not.toBeNull();
    expect(leaving()).toHaveTextContent(/^Year A$/);
    expect(leaving()).toHaveAttribute('data-direction', 'forward');
    expect(leaving()?.parentElement?.style.transform).toBe('translateX(100%)');
    expect(shownFrame()).toHaveTextContent(/^Year B$/);
    expect(leaving()?.querySelector('[data-frame]')).toHaveAttribute('data-frame', '0');
    expect(shownFrame()).toHaveAttribute('data-frame', '1');
    await waitFor(() => {
      expect(saved).toEqual([true]);
    });

    await advance(shoveMilliseconds + finishedFrame);

    expect(leaving()).toBeNull();
    expect(shownFrame()).toHaveTextContent(/^Year B$/);
  });

  it('cuts to the next frame when the year change is turned off', async () => {
    const saved: boolean[] = [];
    server.use(yearChangeSaves((enabled) => saved.push(enabled)));
    await openAnimations();

    await user().click(toggle());

    expect(leaving()).toBeNull();
    expect(shownFrame()).toHaveTextContent(/^Year B$/);
    await waitFor(() => {
      expect(saved).toEqual([false]);
    });
  });

  it('plays the push again on replay while the year change is on', async () => {
    await openAnimations();

    await user().click(replay());
    expect(leaving()).toHaveTextContent(/^Year A$/);
    expect(shownFrame()).toHaveTextContent(/^Year B$/);
    await advance(shoveMilliseconds + finishedFrame);

    await user().click(replay());

    expect(leaving()).toHaveTextContent(/^Year B$/);
    expect(shownFrame()).toHaveTextContent(/^Year A$/);
  });

  it('plays the cut on replay while the year change is off', async () => {
    server.use(refreshSucceeds(sessionWith({ storyYearChangeEnabled: false })));
    renderApp('/settings/animations');
    await screen.findByRole('heading', { level: 1, name: 'Animations' });

    await user().click(replay());

    expect(leaving()).toBeNull();
    expect(shownFrame()).toHaveTextContent(/^Year B$/);
  });

  it('names the two years in German', async () => {
    server.use(refreshSucceeds(sessionIn('de')));
    renderApp('/settings/animations');
    await screen.findByRole('heading', { level: 1, name: 'Animationen' });

    expect(shownFrame()).toHaveTextContent(/^Jahr A$/);
    await user().click(screen.getByRole('button', { name: 'Jahreswechsel erneut abspielen' }));

    expect(leaving()).toHaveTextContent(/^Jahr A$/);
    expect(shownFrame()).toHaveTextContent(/^Jahr B$/);
  });

  it('disables the switch with a note, and plays only cuts, when the device reduces motion', async () => {
    reduceMotion();
    const { container } = await openAnimations();

    expect(toggle()).toBeDisabled();
    expect(toggle()).toBeChecked();
    expect(
      screen.getByText('Your device asks for less motion, so the animations stay off.'),
    ).toBeVisible();

    await user().click(replay());

    expect(leaving()).toBeNull();
    expect(shownFrame()).toHaveTextContent(/^Year B$/);
    expect(await axeResults(container)).toHaveNoViolations();
  });
});

describe('a switch a screen reader flips, with no key or pointer', () => {
  it.each([
    ['Year change', yearChangeSaves],
    ['Star, like and hide', reactionsSaves],
  ])('saves %s once', async (name, saves) => {
    const saved: boolean[] = [];
    server.use(saves((enabled) => saved.push(enabled)));
    await openAnimations();
    const effect = screen.getByRole('switch', { name });

    fireEvent.click(effect);
    await waitFor(() => {
      expect(effect).not.toBeChecked();
    });
    await advance(0);

    expect(saved).toEqual([false]);
  });
});

describe('the way back to Settings', () => {
  const summary = async () => {
    fireEvent.click(screen.getByRole('button', { name: 'Back' }));
    const row = await screen.findByRole('link', { name: 'Animations' });
    expect(screen.getByRole('heading', { level: 1, name: 'Settings' })).toBeVisible();
    return row;
  };

  it('leads there with the Back button, its row saying what was left on', async () => {
    server.use(yearChangeSaves(), reactionsSaves());
    const turnOff = async (name: string) => {
      const effect = screen.getByRole('switch', { name });
      await user().click(effect);
      await waitFor(() => {
        expect(effect).not.toBeChecked();
      });
    };
    await openAnimations();

    expect(await summary()).toHaveAccessibleDescription('On');

    fireEvent.click(screen.getByRole('link', { name: 'Animations' }));
    await screen.findByRole('heading', { level: 1, name: 'Animations' });
    await turnOff('Year change');
    expect(await summary()).toHaveAccessibleDescription('Some on');

    fireEvent.click(screen.getByRole('link', { name: 'Animations' }));
    await screen.findByRole('heading', { level: 1, name: 'Animations' });
    await turnOff('Star, like and hide');
    expect(await summary()).toHaveAccessibleDescription('Off');
  });
});

describe('the year change switch', () => {
  it('settles off and back on, the thumb landing where it did before', async () => {
    server.use(yearChangeSaves(() => undefined));
    const { container } = await openAnimations();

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
    const { container } = await openAnimations();

    expect(toggle()).toBeChecked();
    expect(toggle()).toBeEnabled();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('is off when the account has it off', async () => {
    server.use(refreshSucceeds(sessionWith({ storyYearChangeEnabled: false })));
    renderApp('/settings/animations');

    await screen.findByRole('heading', { level: 1, name: 'Animations' });

    expect(toggle()).not.toBeChecked();
  });

  it('moves only once the account has saved it, keeping the rest of the account', async () => {
    const saved: boolean[] = [];
    const save = hold();
    server.use(yearChangeSaves((enabled) => saved.push(enabled), save.until));
    const { router } = await openAnimations();

    await user().click(toggle());
    await waitFor(() => {
      expect(saved).toEqual([false]);
    });
    expect(toggle()).toBeChecked();
    save.release();

    await waitFor(() => {
      expect(toggle()).not.toBeChecked();
    });
    expect(router.options.context.api.session.user()?.username).toBe('mira');
  });

  it('keeps its place and says so when saving fails', async () => {
    server.use(yearChangeFails(500, 'internal'));
    await openAnimations();

    await user().click(toggle());

    expect(await screen.findByText("Couldn't save the year change. Try again.")).toBeVisible();
    expect(toggle()).toBeChecked();
  });

  it('says the device sent too much when saving is rate-limited', async () => {
    server.use(yearChangeFails(429, 'rate_limited'));
    await openAnimations();

    await user().click(toggle());

    expect(await screen.findByText('Too many attempts from this device.')).toBeVisible();
    expect(toggle()).toBeChecked();
  });

  it('keeps the choice when the save first renews the session', async () => {
    let tries = 0;
    server.use(
      http.put('/api/v1/users/me/year-change', () =>
        ++tries === 1
          ? HttpResponse.json(problem(401, 'invalid_token'), { status: 401 })
          : new HttpResponse(null, { status: 204 }),
      ),
    );
    await openAnimations();

    await user().click(toggle());

    await waitFor(() => {
      expect(toggle()).not.toBeChecked();
    });
    expect(tries).toBe(2);
  });

  it('signs nobody back in when the save lands after signing out', async () => {
    const save = hold();
    server.use(yearChangeSaves(undefined, save.until), logoutSucceeds());
    await openAnimations();

    await user().click(toggle());
    fireEvent.click(screen.getByRole('button', { name: 'Back' }));
    await screen.findByRole('button', { name: 'Account' });
    signOutInSettings();
    await screen.findByRole('heading', { level: 1, name: 'Sign in to access your memories' });
    save.release();
    await advance(0);

    expect(
      screen.getByRole('heading', { level: 1, name: 'Sign in to access your memories' }),
    ).toBeVisible();
  });

  describe('in other tabs', () => {
    async function openIn(tab: Tabs) {
      const rendered = renderApp('/settings/animations', { tabs: tab });
      await within(rendered.container).findByRole('heading', { level: 1, name: 'Animations' });
      return rendered;
    }

    it('follows the tab where it changed, reading it from the account', async () => {
      const tabs = sharedTabs();
      server.use(
        refreshSucceeds(),
        yearChangeSaves(),
        profileAnswers({ storyYearChangeEnabled: false }),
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
        yearChangeSaves(),
        logoutSucceeds(),
        profileAnswers({ storyYearChangeEnabled: false }, read.until),
      );
      const here = await openIn(tabs.tab());
      const there = await openIn(tabs.tab());
      await user().click(toggle(here.container));
      await waitFor(() => {
        expect(toggle(here.container)).not.toBeChecked();
      });

      fireEvent.click(within(there.container).getByRole('button', { name: 'Back' }));
      await within(there.container).findByRole('button', { name: 'Account' });
      signOutInSettings(within(there.container));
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

describe('the star, like and hide switch', () => {
  const reactions = (container: HTMLElement = document.body) =>
    within(container).getByRole('switch', { name: 'Star, like and hide' });
  const replayReactions = () => screen.getByRole('button', { name: 'Replay star, like and hide' });
  const sample = () => within(preview()).getByTestId('reaction-sample');
  const selected = () =>
    [...sample().querySelectorAll('[data-reaction]:has(.reaction-on)')].map((icon) =>
      icon.getAttribute('data-reaction'),
    );
  const particles = (reaction: string) =>
    sample().querySelectorAll(`[data-particle="${reaction}"]`);
  const eye = () => sample().lastElementChild?.firstElementChild as HTMLElement;

  it('plays star, then like, then hide on a sample when turned on', async () => {
    const saved: boolean[] = [];
    server.use(
      refreshSucceeds(sessionWith({ storyReactionsEnabled: false })),
      reactionsSaves((enabled) => saved.push(enabled)),
    );
    const { container } = renderApp('/settings/animations');
    await screen.findByRole('heading', { level: 1, name: 'Animations' });

    await user().click(reactions());
    await advance(0);

    expect(sample().querySelector('[data-reaction="starred"] .reaction-icon')).toHaveClass(
      'text-player-star',
    );
    expect(selected()).toEqual(['starred']);
    expect(particles('starred')).toHaveLength(6);
    await advance(burstMilliseconds);
    expect(selected()).toEqual(['starred', 'liked']);
    expect(sample().querySelector('[data-reaction="liked"] .reaction-icon')).toHaveClass(
      'text-player-like',
    );
    expect(sample().querySelector('[data-reaction="liked"] .reaction-icon')).toHaveStyle({
      transform: 'scale(1)',
    });
    expect(eye()).not.toHaveAttribute('style');
    await advance(burstMilliseconds);
    expect(eye()).toHaveStyle({ transform: 'scale(1, 1)' });
    expect(particles('starred')).toHaveLength(0);
    await waitFor(() => {
      expect(saved).toEqual([true]);
    });
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('only turns star and like on in the sample when turned off', async () => {
    const saved: boolean[] = [];
    server.use(reactionsSaves((enabled) => saved.push(enabled)));
    await openAnimations();

    await user().click(reactions());
    await advance(burstMilliseconds * 2);

    expect(selected()).toEqual(['starred', 'liked']);
    expect(sample().querySelectorAll('[data-particle]')).toHaveLength(0);
    expect(sample().querySelectorAll('[data-reacts]')).toHaveLength(0);
    expect(eye()).not.toHaveAttribute('style');
    await waitFor(() => {
      expect(saved).toEqual([false]);
    });
  });

  it('plays the sample again from the start on replay', async () => {
    await openAnimations();
    await user().click(replayReactions());
    await advance(burstMilliseconds);
    expect(selected()).toEqual(['starred', 'liked']);

    await user().click(replayReactions());
    await advance(0);

    expect(selected()).toEqual(['starred']);
    expect(sample().querySelectorAll('[data-reacts]')).toHaveLength(2);
  });

  it('gives the preview back to the year change once that plays', async () => {
    await openAnimations();
    await user().click(replayReactions());

    await user().click(replay());

    expect(within(preview()).queryByTestId('reaction-sample')).toBeNull();
  });

  it('is disabled and plays only the plain change when the device reduces motion', async () => {
    reduceMotion();
    await openAnimations();

    expect(reactions()).toBeDisabled();
    expect(reactions()).toBeChecked();
    await user().click(replayReactions());
    await advance(burstMilliseconds);

    expect(selected()).toEqual(['starred', 'liked']);
    expect(sample().querySelectorAll('[data-particle]')).toHaveLength(0);
  });

  it('is off when the account has it off', async () => {
    server.use(refreshSucceeds(sessionWith({ storyReactionsEnabled: false })));
    renderApp('/settings/animations');
    await screen.findByRole('heading', { level: 1, name: 'Animations' });

    expect(reactions()).not.toBeChecked();
    expect(toggle()).toBeChecked();
  });

  it('keeps its place and says so when saving fails', async () => {
    server.use(reactionsFails(500, 'internal'));
    await openAnimations();

    await user().click(reactions());

    expect(await screen.findByText("Couldn't save star, like and hide. Try again.")).toBeVisible();
    expect(reactions()).toBeChecked();
  });

  it('follows the tab where it changed, reading it from the account', async () => {
    const tabs = sharedTabs();
    server.use(
      refreshSucceeds(),
      reactionsSaves(),
      profileAnswers({ storyReactionsEnabled: false }),
    );
    const here = renderApp('/settings/animations', { tabs: tabs.tab() });
    await within(here.container).findByRole('heading', { level: 1, name: 'Animations' });
    const there = renderApp('/settings/animations', { tabs: tabs.tab() });
    await within(there.container).findByRole('heading', { level: 1, name: 'Animations' });

    await user().click(reactions(here.container));

    await waitFor(() => {
      expect(reactions(there.container)).not.toBeChecked();
    });
  });
});
