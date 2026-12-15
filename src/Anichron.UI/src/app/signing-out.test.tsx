import { fireEvent, screen, waitFor } from '@testing-library/react';
import { signOutInSettings } from '../test/account';
import { HttpResponse } from 'msw';
import { act } from 'react';
import { beforeEach, describe, expect, it, onTestFinished } from 'vitest';
import { axeResults } from '../test/axe';
import {
  loginRespondsWith,
  logoutRespondsWith,
  logoutSucceeds,
  miraSession,
  problemResponse,
  refreshRespondsWith,
  refreshSucceeds,
} from '../test/handlers/auth';
import {
  assetIdOf,
  eachSeesTheirOwn,
  everyoneHasMemories,
  hold,
  memoriesOf,
} from '../test/handlers/flashbacks';
import { renderApp } from '../test/render-app';
import { server } from '../test/server';
import { advance } from '../test/time';
import { signIn } from '../test/session';
import { homeHeading } from '../test/home';

const findLoginHeading = () =>
  screen.findByRole('heading', { level: 1, name: 'Sign in to access your memories' });

beforeEach(() => {
  server.use(everyoneHasMemories());
});

async function openSignedIn() {
  const rendered = renderApp('/');
  expect(await screen.findByRole('link', memoriesOf('mira'))).toBeVisible();
  fireEvent.click(screen.getByRole('link', { name: 'Settings' }));
  expect(await screen.findByRole('button', { name: 'Account' })).toBeVisible();
  expect(await screen.findByRole('link', { name: 'Hidden, 0' })).toBeVisible();
  return rendered;
}

const busyScreen = '';

function screensShownIn(container: HTMLElement) {
  const shown: string[] = [];
  const record = () => {
    const headings = [...container.querySelectorAll('h1')]
      .map((heading) => heading.textContent)
      .join(' / ');
    if (shown.at(-1) !== headings) shown.push(headings);
  };
  const observer = new MutationObserver(record);
  observer.observe(container, {
    childList: true,
    subtree: true,
    characterData: true,
  });
  return {
    shown,
    stop: () => {
      observer.disconnect();
    },
  };
}

const signOut = () => {
  signOutInSettings();
};

describe('signing out', () => {
  it('ends the session on the server, forgets it and lands on the login screen, with nowhere to return to', async () => {
    const bearers: (string | null)[] = [];
    server.use(
      refreshSucceeds(),
      logoutSucceeds((bearer) => bearers.push(bearer)),
    );
    const { router, container } = await openSignedIn();
    expect(await axeResults(container)).toHaveNoViolations();

    signOut();

    expect(await findLoginHeading()).toBeVisible();
    await waitFor(() => {
      expect(router.state.location.href).toBe('/login');
    });
    expect(bearers).toEqual([`Bearer ${miraSession.accessToken}`]);
    expect(screen.queryByRole('link', memoriesOf('mira'))).toBeNull();
    await act(() => router.navigate({ to: '/' }));
    expect(router.state.location.pathname).toBe('/login');
  });

  it('goes straight to the login screen, showing no signed-in screen on the way', async () => {
    server.use(refreshSucceeds(), logoutSucceeds());
    const { container } = await openSignedIn();
    const screens = screensShownIn(container);
    onTestFinished(screens.stop);

    signOut();

    expect(await findLoginHeading()).toBeVisible();
    await advance(1000);
    expect(screens.shown).toEqual([busyScreen, 'Sign in to access your memories']);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('returns to the page a session expired on after signing in again', async () => {
    let refreshes = 0;
    server.use(
      refreshRespondsWith(() =>
        ++refreshes === 1 ? HttpResponse.json(miraSession) : problemResponse(401, 'unauthorized'),
      ),
      logoutSucceeds(),
      loginRespondsWith(() => HttpResponse.json(miraSession)),
    );
    const { router } = await openSignedIn();
    signOut();
    expect(await findLoginHeading()).toBeVisible();
    signIn('mira');
    expect(await screen.findByRole('link', memoriesOf('mira'))).toBeVisible();

    await advance(miraSession.expiresIn * 1000);

    expect(await findLoginHeading()).toBeVisible();
    expect(router.state.location.href).toBe('/login?redirect=%2F');
  });

  it('renews an expired access token first, so the server ends the session', async () => {
    let refreshes = 0;
    const bearers: (string | null)[] = [];
    server.use(
      refreshRespondsWith(() =>
        HttpResponse.json({ ...miraSession, accessToken: `token-${String(++refreshes)}` }),
      ),
      logoutRespondsWith(() => {
        bearers.push(`token-${String(refreshes)}`);
        return refreshes === 1
          ? problemResponse(401, 'unauthorized')
          : new HttpResponse(null, { status: 204 });
      }),
    );
    await openSignedIn();

    signOut();

    expect(await findLoginHeading()).toBeVisible();
    expect(bearers).toEqual(['token-1', 'token-2']);
  });

  it.each([
    ['answered 401', 401, 'refresh_token_invalid'],
    ['unavailable', 503, 'service_unavailable'],
  ] as const)(
    'signs out without asking the server again when the refresh after a 401 is %s',
    async (_, status, code) => {
      let refreshes = 0;
      let logouts = 0;
      server.use(
        refreshRespondsWith(() =>
          ++refreshes === 1 ? HttpResponse.json(miraSession) : problemResponse(status, code),
        ),
        logoutRespondsWith(() => {
          logouts++;
          return problemResponse(401, 'unauthorized');
        }),
      );
      await openSignedIn();

      signOut();

      expect(await findLoginHeading()).toBeVisible();
      expect(refreshes).toBe(2);
      expect(logouts).toBe(1);
    },
  );

  it('stops renewing the session it ended', async () => {
    let refreshes = 0;
    server.use(
      refreshRespondsWith(() => {
        refreshes++;
        return HttpResponse.json(miraSession);
      }),
      logoutSucceeds(),
    );
    await openSignedIn();

    signOut();
    expect(await findLoginHeading()).toBeVisible();

    await advance(miraSession.expiresIn * 1000);
    expect(refreshes).toBe(1);
    expect(
      screen.getByRole('heading', { level: 1, name: 'Sign in to access your memories' }),
    ).toBeVisible();
  });

  it('signs out this tab even when the server cannot be reached', async () => {
    server.use(
      refreshSucceeds(),
      logoutRespondsWith(() => HttpResponse.error()),
    );
    const { router } = await openSignedIn();

    signOut();

    expect(await findLoginHeading()).toBeVisible();
    await act(() => router.navigate({ to: '/' }));
    expect(router.state.location.pathname).toBe('/login');
  });

  it('leaves nothing of the previous user for the next one to see', async () => {
    const noor = { ...miraSession.user, username: 'noor', email: 'noor@example.com' };
    const answered: string[] = [];
    const noorsDay = hold();
    const holds = new Map([['noor', noorsDay.until]]);
    server.use(
      refreshSucceeds({ ...miraSession, accessToken: 'token-mira' }),
      logoutSucceeds(),
      loginRespondsWith(() =>
        HttpResponse.json({ ...miraSession, accessToken: 'token-noor', user: noor }),
      ),
      eachSeesTheirOwn(answered, holds),
    );
    const { container } = await openSignedIn();
    signOut();
    expect(await findLoginHeading()).toBeVisible();
    answered.length = 0;

    signIn('noor');
    expect(await screen.findByRole('heading', homeHeading)).toBeVisible();
    await advance(1000);

    expect(screen.queryByRole('link', memoriesOf('mira'))).toBeNull();
    expect(container.innerHTML).not.toContain(assetIdOf('mira'));

    noorsDay.release();
    expect(await screen.findByRole('link', memoriesOf('noor'))).toBeVisible();
    expect(container.innerHTML).toContain(assetIdOf('noor'));
    expect(container.innerHTML).not.toContain(assetIdOf('mira'));
    expect(answered).not.toContain('mira');
    expect(answered).toContain('noor');
    expect(await axeResults(container)).toHaveNoViolations();
  });
});
