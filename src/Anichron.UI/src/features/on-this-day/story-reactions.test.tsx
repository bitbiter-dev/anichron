import { fireEvent, screen, within, waitFor } from '@testing-library/react';
import { signOutInSettings } from '../../test/account';
import { http, HttpResponse } from 'msw';
import { act } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { interactionAnswers, type Interacted } from '../../test/handlers/assets';
import {
  loginRespondsWith,
  logoutSucceeds,
  miraSession,
  problemResponse,
  refreshSucceeds,
} from '../../test/handlers/auth';
import {
  hold,
  memory,
  onThisDayAnswers,
  recentDaysAnswers,
  recentDaysOf,
  seenAnswers,
  todayAnd,
  yearGroup,
} from '../../test/handlers/flashbacks';
import { sessionWith } from '../../test/handlers/profile';
import { reduceMotion } from '../../test/reduced-motion';
import { renderApp } from '../../test/render-app';
import { server } from '../../test/server';
import { becomes } from '../../test/visibility';
import { advance, user } from '../../test/time';
import { toastsLeft } from '../../test/toasts';
import { signIn } from '../../test/session';
import {
  ids,
  preview,
  storyName,
  threeYears,
  flashback,
  landingName,
  todayCard,
  story,
  button,
  showing,
  swipe,
  landing,
  pushLands,
  middle,
  allOnScreen,
  onScreen,
  segment,
  shown,
  openLanding,
  openStory,
  serveThreeYears,
  previewsNotPrefetched,
  toast,
} from '../../test/story';

beforeEach(serveThreeYears);

describe('starring, liking and hiding', () => {
  let sent: Interacted[];
  let answer: (interacted: Interacted) => Response | Promise<Response> | undefined;
  const refused = () => problemResponse(500, 'unknown');
  const segments = () => allOnScreen('ol > li');

  let saved: Map<string, object>;

  const withSaved = (days: ReturnType<typeof threeYears>) =>
    days
      .map((group) => ({
        ...group,
        assets: group.assets
          .map((asset) => ({
            ...asset,
            interaction: { ...asset.interaction, ...saved.get(asset.id) },
          }))
          .filter((asset) => !asset.interaction.hidden),
      }))
      .filter((group) => group.assets.length > 0);

  beforeEach(() => {
    sent = [];
    saved = new Map();
    answer = () => undefined;
    server.use(
      refreshSucceeds(sessionWith({ storyReactionsEnabled: false })),
      onThisDayAnswers(
        todayAnd(['2024-11-11', '2026-11-11'], (date) => {
          flashback.requested.push(date);
          return withSaved(flashback.years);
        }),
      ),
      interactionAnswers(sent, async (interacted) => {
        const failed = await answer(interacted);
        if (!failed)
          saved.set(interacted.id, { ...saved.get(interacted.id), ...(interacted.body as object) });
        return failed;
      }),
    );
  });

  function later() {
    let settle: (response?: Response) => void = () => undefined;
    const settled = new Promise<Response | undefined>((resolve) => {
      settle = resolve;
    });
    answer = () => settled as Promise<Response>;
    return (response?: Response) => {
      settle(response);
    };
  }

  it('stops reloading the day once the next change starts', async () => {
    await openStory('/day/2026-11-11?year=2025');
    const reload = hold();
    const reloads: AbortSignal[] = [];
    server.use(
      http.get('/api/v1/flashbacks/on-this-day', async ({ request }) => {
        reloads.push(request.signal);
        await reload.until;
        return HttpResponse.json({ date: '2026-11-11', years: withSaved(flashback.years) });
      }),
    );
    fireEvent.click(button('Star'));
    await waitFor(() => {
      expect(reloads).toHaveLength(1);
    });

    fireEvent.click(button('Like'));
    await advance(0);

    expect(reloads[0]?.aborted).toBe(true);
    reload.release();
  });

  it.each([
    ['Star', 'starred'],
    ['Like', 'liked'],
  ])('%s toggles at once and sends only that field', async (name, flag) => {
    await openStory('/day/2026-11-11?year=2025');
    const respond = later();

    fireEvent.click(button(name));
    await advance(0);

    expect(button(name)).toHaveAttribute('aria-pressed', 'true');
    respond();
    await advance(0);
    fireEvent.click(button(name));
    await advance(0);
    expect(button(name)).toHaveAttribute('aria-pressed', 'false');
    fireEvent.click(button(name));
    await advance(0);
    fireEvent.click(button('Next'));
    expect(button(name)).toHaveAttribute('aria-pressed', 'false');
    expect(sent).toEqual([
      { id: ids.a2025, body: { [flag]: true } },
      { id: ids.a2025, body: { [flag]: false } },
      { id: ids.a2025, body: { [flag]: true } },
    ]);
  });

  it('shows what each memory has saved', async () => {
    flashback.years = [
      yearGroup(
        2025,
        memory(ids.a2025, 2025, {
          interaction: { starred: true, liked: false, hidden: false, displayWeight: 1 },
        }),
        memory(ids.b2025, 2025, {
          interaction: { starred: false, liked: true, hidden: false, displayWeight: 1 },
        }),
      ),
    ];
    await openStory('/day/2026-11-11?year=2025');

    expect(button('Star')).toHaveAttribute('aria-pressed', 'true');
    expect(button('Like')).toHaveAttribute('aria-pressed', 'false');
    fireEvent.click(button('Next'));
    expect(button('Star')).toHaveAttribute('aria-pressed', 'false');
    expect(button('Like')).toHaveAttribute('aria-pressed', 'true');
  });

  const starredAndLiked = { starred: true, liked: true, hidden: false, displayWeight: 1 };

  it.each(['Star', 'Like'])(
    '%s turned on pauses the story, which plays on from where it stopped with Play',
    async (name) => {
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await advance(4000);

      await user().click(button(name));
      await advance(30_000);
      expect(showing()).toBe(preview(ids.a2025));
      expect(segment(0)).toHaveStyle({ animationPlayState: 'paused' });

      await user().click(button('Play'));
      await advance(999);
      expect(showing()).toBe(preview(ids.a2025));
      await advance(1);
      expect(showing()).toBe(preview(ids.b2025));
    },
  );

  it.each(['Star', 'Like'])('%s turned off lets the story play on', async (name) => {
    flashback.years = [
      yearGroup(
        2025,
        memory(ids.a2025, 2025, { interaction: starredAndLiked }),
        memory(ids.b2025, 2025),
      ),
    ];
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await advance(4000);

    await user().click(button(name));

    expect(button('Pause')).toBeVisible();
    await advance(999);
    expect(showing()).toBe(preview(ids.a2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it.each([
    ['a tap on an edge', 'Star', () => user().click(button('Next'))],
    ['a tap in the middle', 'Star', () => user().click(middle())],
    ['a swipe', 'Star', () => swipe(-200, 0)],
    ['a tap on an edge', 'Like', () => user().click(button('Next'))],
  ])('plays on from the next memory after %s once %s paused it', async (_, reaction, move) => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(button(reaction));

    await move();
    await shown();

    expect(showing()).toBe(preview(ids.b2025));
    expect(button('Pause')).toBeVisible();
    await advance(5000);
    expect(showing()).toBe(preview(ids.a2023));
  });

  it('stays paused through a star and a move when the pause button paused it', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(button('Pause'));

    await user().click(button('Star'));
    expect(button('Play')).toBeVisible();
    await user().click(button('Next'));

    expect(showing()).toBe(preview(ids.b2025));
    expect(button('Play')).toBeVisible();
  });

  it('stays paused through a move when the pause button paused it after a star and Play', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(button('Star'));
    await user().click(button('Play'));
    await user().click(button('Pause'));

    await user().click(button('Next'));

    expect(button('Play')).toBeVisible();
  });

  it('shows its toasts in the dark glass, over the player that is black in both themes', async () => {
    answer = refused;
    await openStory('/day/2026-11-11?year=2025');

    fireEvent.click(button('Like'));
    await advance(0);

    expect(toast().closest('[role="region"]')).toHaveClass('scheme-dark');
  });

  it("rolls back a change that couldn't be saved and says so, politely, for 5 s", async () => {
    answer = refused;
    await openStory('/day/2026-11-11?year=2025');

    fireEvent.click(button('Like'));
    await advance(0);

    expect(button('Like')).toHaveAttribute('aria-pressed', 'false');
    expect(within(toast()).getByRole('status')).toHaveTextContent("Couldn't save");
    expect(toast()).toBeVisible();
    await advance(4999);
    expect(screen.queryByRole('alertdialog')).not.toBeNull();
    await advance(1);
    expect(screen.getByRole('alertdialog')).toHaveAttribute('data-leaving');
    await toastsLeft();
    expect(screen.queryByRole('alertdialog')).toBeNull();
  });

  it("rolls back a change that couldn't be saved while the day can't be reloaded either", async () => {
    answer = refused;
    await openStory('/day/2026-11-11?year=2025');
    server.use(onThisDayAnswers(() => problemResponse(503, 'service_unavailable')));

    fireEvent.click(button('Star'));
    await advance(0);

    expect(button('Star')).toHaveAttribute('aria-pressed', 'false');
    expect(within(toast()).getByRole('status')).toHaveTextContent("Couldn't save");
  });

  it('refuses a star while the server cannot be reached, and keeps one once it can', async () => {
    answer = () => HttpResponse.error();
    await openStory('/day/2026-11-11?year=2025');

    fireEvent.click(button('Star'));
    await advance(0);

    expect(button('Star')).toHaveAttribute('aria-pressed', 'false');
    expect(within(toast()).getByRole('status')).toHaveTextContent(
      'Anichron is temporarily unavailable. Try again shortly.',
    );

    answer = () => undefined;
    fireEvent.click(button('Star'));
    await advance(0);

    expect(button('Star')).toHaveAttribute('aria-pressed', 'true');
    expect(saved.get(ids.a2025)).toEqual({ starred: true });
  });

  it('rolls back only the change that failed', async () => {
    await openStory('/day/2026-11-11?year=2025');
    const respond = later();
    fireEvent.click(button('Star'));
    await advance(0);
    answer = () => undefined;
    fireEvent.click(button('Like'));
    await advance(0);

    respond(refused());
    await advance(0);

    expect(button('Star')).toHaveAttribute('aria-pressed', 'false');
    expect(button('Like')).toHaveAttribute('aria-pressed', 'true');
  });

  it('keeps a change through a reload of its day that was already on its way, and only that reload', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2025');
    await waitFor(() => {
      expect(router.options.context.queryClient.isFetching()).toBe(0);
    });
    let reload: (response: Response) => void = () => undefined;
    let recentDays: (days: ReturnType<typeof threeYears>) => void = () => undefined;
    const recentAnswered = new Promise<ReturnType<typeof threeYears>>((resolve) => {
      recentDays = resolve;
    });
    let reloading = false;
    server.use(
      onThisDayAnswers((date) =>
        date === '2026-11-11' && !reloading
          ? new Promise<Response>((resolve) => {
              reloading = true;
              reload = resolve;
            })
          : date === '2026-11-11'
            ? withSaved(flashback.years)
            : [],
      ),
      recentDaysAnswers(async (window) => {
        const days = await recentAnswered;
        return recentDaysOf((date) => (date === '2026-11-10' ? days : []))(window);
      }),
    );
    act(() => {
      becomes('visible');
    });
    await advance(0);

    fireEvent.click(button('Star'));
    await advance(0);
    reload(Response.json({ date: '2026-11-11', years: threeYears() }));
    recentDays([yearGroup(2024, memory(ids.a2025, 2024))]);
    await advance(0);

    expect(button('Star')).toHaveAttribute('aria-pressed', 'true');
    fireEvent.click(screen.getByRole('button', { name: 'Close' }));
    await advance(0);
    expect(await screen.findByRole('link', { name: 'Yesterday, not seen yet' })).toBeVisible();
  });

  it('reloads the day once its last change is saved, not before', async () => {
    await openStory('/day/2026-11-11?year=2025');
    const respond = later();
    const held = answer;
    answer = (interacted) =>
      'liked' in (interacted.body as object) ? held(interacted) : undefined;
    fireEvent.click(button('Star'));
    fireEvent.click(button('Like'));
    await waitFor(() => {
      expect(saved.has(ids.a2025)).toBe(true);
    });
    await advance(1000);
    expect(sent).toHaveLength(2);
    expect(flashback.requested).toHaveLength(1);
    expect(button('Like')).toHaveAttribute('aria-pressed', 'true');

    respond();
    await advance(0);

    expect(flashback.requested).toHaveLength(2);
    expect(button('Like')).toHaveAttribute('aria-pressed', 'true');
  });

  it('reloads the landing screen again once a hide made just before closing is saved', async () => {
    await openLanding();
    const first = () => todayCard().querySelector('[data-shown] img')?.getAttribute('src');
    fireEvent.click(todayCard());
    await screen.findByRole('dialog', { name: storyName });
    const respond = later();
    fireEvent.click(button('Hide'));
    fireEvent.click(button('Close'));
    await advance(0);
    expect(first()).toContain(ids.a2025);

    respond();
    await advance(0);

    await waitFor(() => {
      expect(first()).toContain(ids.b2025);
    });
  });

  it('keeps showing a memory the server has since left out, as it was', async () => {
    flashback.years = [
      yearGroup(
        2025,
        memory(ids.a2025, 2025, {
          interaction: { starred: true, liked: false, hidden: false, displayWeight: 1 },
        }),
      ),
    ];
    await openStory('/day/2026-11-11?year=2025');
    flashback.years = [];
    act(() => {
      becomes('visible');
    });
    await advance(1000);

    expect(flashback.requested).toHaveLength(2);
    expect(showing()).toBe(preview(ids.a2025));
    expect(button('Star')).toHaveAttribute('aria-pressed', 'true');
  });

  it('does not reorder the open story when a later memory is starred', async () => {
    await openStory('/day/2026-11-11?year=2025');
    fireEvent.click(button('Next'));
    fireEvent.click(button('Star'));
    await advance(0);

    fireEvent.click(button('Previous'));

    expect(showing()).toBe(preview(ids.a2025));
  });

  it("writes the toast's Undo in the text colour, underlined", async () => {
    await openStory('/day/2026-11-11?year=2025');

    fireEvent.click(button('Hide'));
    await advance(0);

    const undo = within(toast()).getByRole('button', { name: 'Undo' });
    expect(undo).toHaveClass('text-fg', 'underline');
  });

  it('hides a memory at once, moves to the next and offers Undo for 5 s', async () => {
    await openStory('/day/2026-11-11?year=2025');

    fireEvent.click(button('Hide'));

    expect(showing()).toBe(preview(ids.b2025));
    expect(segments()).toHaveLength(1);
    await advance(0);
    expect(sent).toEqual([{ id: ids.a2025, body: { hidden: true } }]);
    expect(within(toast()).getByRole('status')).toHaveTextContent('Memory hidden');
    expect(within(toast()).getByRole('button', { name: 'Undo' })).toBeVisible();
    fireEvent.click(button('Previous'));
    expect(showing()).toBe(preview(ids.b2025));
    await advance(4999);
    expect(screen.queryByRole('alertdialog')).not.toBeNull();
    await advance(1);
    expect(screen.getByRole('alertdialog')).toHaveAttribute('data-leaving');
    await toastsLeft();
    expect(screen.queryByRole('alertdialog')).toBeNull();
  });

  it('gives the memory after a hidden one its own clock', async () => {
    previewsNotPrefetched();
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await advance(4000);

    fireEvent.click(button('Hide'));
    await advance(4000);
    expect(await shown()).toBe(preview(ids.b2025));
    await advance(4999);
    expect(showing()).toBe(preview(ids.b2025));
    await advance(1);
    expect(await shown()).toBe(preview(ids.a2023));
  });

  it('puts a hidden memory back where it was with Undo and shows it again', async () => {
    await openStory('/day/2026-11-11?year=2025');
    fireEvent.click(button('Hide'));
    await advance(0);
    expect(await axeResults(document.body)).toHaveNoViolations();

    await user().click(within(toast()).getByRole('button', { name: 'Undo' }));
    await advance(0);

    expect(showing()).toBe(preview(ids.a2025));
    expect(segments()).toHaveLength(2);
    await toastsLeft();
    expect(screen.queryByRole('alertdialog')).toBeNull();
    expect(sent).toEqual([
      { id: ids.a2025, body: { hidden: true } },
      { id: ids.a2025, body: { hidden: false } },
    ]);
    fireEvent.click(button('Next'));
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('offers Undo for the last of two hidden memories only, the first one staying hidden', async () => {
    await openStory('/day/2026-11-11?year=2025');
    fireEvent.click(button('Hide'));
    fireEvent.click(button('Hide'));
    await pushLands();
    await toastsLeft();

    fireEvent.click(within(toast()).getByRole('button', { name: 'Undo' }));
    await pushLands();

    expect(showing()).toBe(preview(ids.b2025));
    expect(segments()).toHaveLength(1);
    expect(sent).toEqual([
      { id: ids.a2025, body: { hidden: true } },
      { id: ids.b2025, body: { hidden: true } },
      { id: ids.b2025, body: { hidden: false } },
    ]);
  });

  it('puts a memory back at its own place when its hide fails after the next one was hidden', async () => {
    await openStory('/day/2026-11-11?year=2025');
    const respond = later();
    fireEvent.click(button('Hide'));
    await advance(0);
    answer = () => undefined;
    fireEvent.click(button('Hide'));
    await advance(0);
    expect(showing()).toBe(preview(ids.a2023));
    await pushLands();

    respond(refused());
    await advance(0);

    expect(showing()).toBe(preview(ids.a2025));
    await toastsLeft();
    expect(screen.getByRole('alertdialog', { name: "Couldn't save" })).toBeVisible();
    expect(screen.getByRole('alertdialog', { name: 'Memory hidden' })).toBeVisible();
    expect(await axeResults(document.body)).toHaveNoViolations();
    await pushLands();
    expect(segments()).toHaveLength(1);
    fireEvent.click(button('Next'));
    await pushLands();
    expect(showing()).toBe(preview(ids.a2023));
    fireEvent.click(button('Previous'));
    expect(showing()).toBe(preview(ids.a2025));
  });

  it('leaves out a year group whose memories are all hidden, until Undo', async () => {
    await openStory('/day/2026-11-11?year=2023');
    fireEvent.click(button('Hide'));
    await pushLands();
    expect(showing()).toBe(preview(ids.a2021));
    expect(within(story()).getByText('5 years ago, today')).toBeVisible();

    fireEvent.click(button('Previous'));
    expect(await shown()).toBe(preview(ids.b2025));
    await pushLands();
    await swipe(-60, 0);
    expect(showing()).toBe(preview(ids.a2021));
    await swipe(60, 0);
    expect(showing()).toBe(preview(ids.b2025));
    fireEvent.click(within(toast()).getByRole('button', { name: 'Undo' }));
    expect(showing()).toBe(preview(ids.a2023));
    await waitFor(() => {
      expect(flashback.requested).toHaveLength(3);
    });
    expect(sent).toEqual([
      { id: ids.a2023, body: { hidden: true } },
      { id: ids.a2023, body: { hidden: false } },
    ]);
  });

  it('slides again from the start when an Undo moves to another year group mid-slide', async () => {
    const leaving = () => story().querySelector('[inert][data-direction]');
    await openStory('/day/2026-11-11?year=2023');
    fireEvent.click(button('Hide'));
    await pushLands();
    fireEvent.click(button('Previous'));
    await advance(200);
    expect(leaving()?.getAttribute('data-direction')).toBe('back');

    fireEvent.click(within(toast()).getByRole('button', { name: 'Undo' }));
    await advance(0);

    expect(showing()).toBe(preview(ids.a2023));
    expect(leaving()?.getAttribute('data-direction')).toBe('forward');
    const bar = story().querySelector('[data-floating]') as HTMLElement;
    expect(bar.style.transform).toBe('translateX(-100cqw)');
    await advance(150);
    expect(bar.style.transform).toBe('translateX(-100cqw)');
    await advance(landing - 151);
    expect(leaving()).not.toBeNull();
    await advance(1);
    expect(leaving()).toBeNull();
  });

  it('goes back from a year group past the hidden memories at the end of the one before', async () => {
    await openStory('/day/2026-11-11?year=2025');
    fireEvent.click(button('Next'));
    fireEvent.click(button('Hide'));
    await advance(0);
    expect(showing()).toBe(preview(ids.a2023));
    await pushLands();

    fireEvent.click(button('Previous'));

    expect(showing()).toBe(preview(ids.a2025));
  });

  it('closes when the last memory is hidden', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2021');
    fireEvent.click(button('Next'));

    fireEvent.click(button('Hide'));
    await advance(0);

    expect(router.state.location.href).toBe('/');
    expect(sent).toEqual([{ id: ids.b2021, body: { hidden: true } }]);
  });

  it("brings a memory back when its hide couldn't be saved, and says so", async () => {
    await openStory('/day/2026-11-11?year=2025');
    const respond = later();
    fireEvent.click(button('Hide'));
    await advance(0);
    expect(showing()).toBe(preview(ids.b2025));

    respond(refused());
    await advance(0);

    expect(showing()).toBe(preview(ids.a2025));
    expect(segments()).toHaveLength(2);
    await toastsLeft();
    expect(within(toast()).getByRole('status')).toHaveTextContent("Couldn't save");
    expect(screen.queryByRole('button', { name: 'Undo' })).toBeNull();
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it.each([
    ['Like', 'service_unavailable', 503, 'Anichron is temporarily unavailable. Try again shortly.'],
    ['Hide', 'rate_limited', 429, 'Too many attempts from this device.'],
  ] as const)(
    'says why a %s could not be saved when the server tells (%s)',
    async (name, code, status, message) => {
      answer = () => problemResponse(status, code);
      await openStory('/day/2026-11-11?year=2025');

      fireEvent.click(button(name));
      await advance(0);
      await toastsLeft();

      expect(within(toast()).getByRole('status')).toHaveTextContent(message);
    },
  );

  it("hides a memory again when its Undo couldn't be saved", async () => {
    await openStory('/day/2026-11-11?year=2025');
    fireEvent.click(button('Hide'));
    await advance(0);
    answer = refused;

    fireEvent.click(within(toast()).getByRole('button', { name: 'Undo' }));
    await advance(0);

    expect(showing()).toBe(preview(ids.b2025));
    expect(segments()).toHaveLength(1);
    await toastsLeft();
    expect(within(toast()).getByRole('status')).toHaveTextContent("Couldn't save");
  });

  it("drops a memory whose Undo couldn't be saved without moving on from where the story is", async () => {
    previewsNotPrefetched();
    await openStory('/day/2026-11-11?year=2025');
    fireEvent.click(button('Hide'));
    await advance(0);
    const respond = later();
    fireEvent.click(within(toast()).getByRole('button', { name: 'Undo' }));
    fireEvent.click(button('Next'));
    await shown();
    await advance(3000);

    respond(refused());
    await advance(0);

    expect(showing()).toBe(preview(ids.b2025));
    expect(segments()).toHaveLength(1);
    expect(onScreen('ol span')?.getAttribute('data-state')).toBe('playing');
    await advance(1999);
    expect(showing()).toBe(preview(ids.b2025));
    await advance(1);
    expect(await shown()).toBe(preview(ids.a2023));
  });

  it("drops a memory whose Undo couldn't be saved while another year group plays", async () => {
    await openStory('/day/2026-11-11?year=2025');
    fireEvent.click(button('Hide'));
    await advance(0);
    const respond = later();
    fireEvent.click(within(toast()).getByRole('button', { name: 'Undo' }));
    fireEvent.keyDown(document, { key: 'ArrowRight', shiftKey: true });
    expect(showing()).toBe(preview(ids.a2023));

    respond(refused());
    await pushLands();

    expect(showing()).toBe(preview(ids.a2023));
    fireEvent.click(button('Previous'));
    expect(showing()).toBe(preview(ids.b2025));
    await pushLands();
    expect(segments()).toHaveLength(1);
  });

  it('does nothing more once closed when an Undo fails afterwards', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2025');
    fireEvent.click(button('Hide'));
    await advance(0);
    const respond = later();
    fireEvent.click(within(toast()).getByRole('button', { name: 'Undo' }));
    fireEvent.click(button('Next'));
    fireEvent.click(screen.getByRole('button', { name: 'Close' }));
    await advance(0);

    respond(refused());
    await advance(10_000);

    expect(router.state.location.href).toBe('/');
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('does nothing more once closed when a hide fails afterwards', async () => {
    flashback.years = [
      yearGroup(
        2025,
        memory(ids.a2025, 2025, {
          proxies: { thumbnail: null, preview: null, compactPreview: null, video: null },
        }),
      ),
    ];
    const { router } = await openLanding();
    fireEvent.click(todayCard());
    await screen.findByRole('dialog', { name: storyName });
    const respond = later();
    fireEvent.click(button('Hide'));
    await advance(0);
    expect(screen.queryByRole('dialog')).toBeNull();
    act(() => {
      void router.navigate({ to: '/settings' });
    });
    await advance(0);

    respond(refused());
    await advance(10_000);

    expect(router.state.location.href).toBe('/settings');
  });

  it('reaches Undo from the keyboard', async () => {
    await openStory('/day/2026-11-11?year=2025');
    fireEvent.click(button('Hide'));
    await advance(0);

    await user().keyboard('{F6}{Tab}{Tab}');

    expect(within(toast()).getByRole('button', { name: 'Undo' })).toHaveFocus();
  });

  describe('animated', () => {
    const hideMilliseconds = 500;
    const finishedFrame = 16;
    const nextTask = 1;
    const particles = (reaction: string) =>
      story().querySelectorAll(`[data-particle="${reaction}"]`);
    const pulled = () => story().querySelector('[data-hides]') as HTMLElement;
    function sizedForTheEye() {
      vi.spyOn(pulled(), 'getBoundingClientRect').mockReturnValue(
        DOMRect.fromRect({ width: 390, height: 844 }),
      );
      vi.spyOn(HTMLImageElement.prototype, 'naturalWidth', 'get').mockReturnValue(390);
      vi.spyOn(HTMLImageElement.prototype, 'naturalHeight', 'get').mockReturnValue(844);
      const eye = button('Hide').querySelector('svg')?.parentElement as HTMLElement;
      vi.spyOn(eye, 'getBoundingClientRect').mockReturnValue(
        DOMRect.fromRect({ x: 240, y: 780, width: 24, height: 24 }),
      );
    }
    beforeEach(() => {
      server.use(refreshSucceeds());
    });

    it('pulls the picture into the eye, with the story still, before the memory leaves and Undo is offered', async () => {
      const { container } = await openStory('/day/2026-11-11?year=2025');
      await shown();
      sizedForTheEye();

      fireEvent.click(button('Hide'));
      await advance(125);
      expect(pulled().style.transform).toBe('translateY(0px) scale(1, 0.92)');
      await advance(hideMilliseconds - 125);

      expect(showing()).toBe(preview(ids.a2025));
      expect(segment(0)).toHaveStyle({ animationPlayState: 'paused' });
      expect(screen.queryByRole('alertdialog')).toBeNull();
      expect(sent).toEqual([]);
      await advance(finishedFrame);
      expect(showing()).toBe(preview(ids.b2025));
      await waitFor(() => {
        expect(sent).toEqual([{ id: ids.a2025, body: { hidden: true } }]);
      });
      expect(within(screen.getByRole('alertdialog')).getByRole('status')).toHaveTextContent(
        'Memory hidden',
      );
      expect(await axeResults(container)).toHaveNoViolations();
    });

    it('brings the memory back with Undo at once, at its full size', async () => {
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      sizedForTheEye();

      fireEvent.click(button('Hide'));
      await advance(hideMilliseconds / 2);
      expect(pulled().style.transform).toMatch(/scale\(1, 0\.92\)$/);
      await advance(hideMilliseconds / 2 + finishedFrame + nextTask);
      expect(showing()).toBe(preview(ids.b2025));

      fireEvent.click(within(toast()).getByRole('button', { name: 'Undo' }));

      expect(showing()).toBe(preview(ids.a2025));
      expect(pulled().style.transform).toBe('');
      expect(story().querySelector('[inert][data-direction]')).toBeNull();
      await advance(hideMilliseconds / 2);
      expect(pulled().style.transform).toBe('');
    });

    it('runs the clock of the next memory from its start once the hidden one left', async () => {
      previewsNotPrefetched();
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await advance(4000);

      fireEvent.click(button('Hide'));
      await advance(hideMilliseconds + finishedFrame);
      expect(await shown()).toBe(preview(ids.b2025));
      await advance(4999);
      expect(showing()).toBe(preview(ids.b2025));
      await advance(1);

      expect(await shown()).toBe(preview(ids.a2023));
    });

    it('does nothing on a second press while Hide plays', async () => {
      await openStory('/day/2026-11-11?year=2025');

      fireEvent.click(button('Hide'));
      await advance(hideMilliseconds / 2);
      fireEvent.click(button('Hide'));
      await advance(hideMilliseconds + finishedFrame);

      expect(showing()).toBe(preview(ids.b2025));
      await waitFor(() => {
        expect(sent).toEqual([{ id: ids.a2025, body: { hidden: true } }]);
      });
      fireEvent.click(button('Hide'));
      await advance(hideMilliseconds + finishedFrame);
      await waitFor(() => {
        expect(sent).toEqual([
          { id: ids.a2025, body: { hidden: true } },
          { id: ids.b2025, body: { hidden: true } },
        ]);
      });
    });

    it('hides the memory it was pressed on when the story moved on meanwhile', async () => {
      await openStory('/day/2026-11-11?year=2025');

      fireEvent.click(button('Hide'));
      fireEvent.click(button('Next'));
      await advance(hideMilliseconds + finishedFrame);

      expect(showing()).toBe(preview(ids.b2025));
      await waitFor(() => {
        expect(sent).toEqual([{ id: ids.a2025, body: { hidden: true } }]);
      });
      fireEvent.click(button('Previous'));
      expect(showing()).toBe(preview(ids.b2025));
    });

    it('hides nothing once the story closed while Hide played', async () => {
      await openStory('/day/2026-11-11?year=2025');

      fireEvent.click(button('Hide'));
      fireEvent.click(button('Close'));
      await advance(hideMilliseconds + finishedFrame);

      expect(screen.queryByRole('dialog', { name: storyName })).toBeNull();
      expect(sent).toEqual([]);
    });

    it('hides at once under reduced motion', async () => {
      reduceMotion();
      await openStory('/day/2026-11-11?year=2025');

      fireEvent.click(button('Hide'));

      expect(showing()).toBe(preview(ids.b2025));
    });

    it('sends Star with its spin and Like beside it, and turns down a press on Star until its spin lands and until its burst ends', async () => {
      await openStory('/day/2026-11-11?year=2025');

      fireEvent.click(button('Star'));
      await advance(0);

      expect(button('Star')).toHaveAttribute('aria-pressed', 'true');
      expect(button('Star')).toHaveAttribute('data-reacts', 'true');
      expect(particles('starred')).toHaveLength(6);
      for (const particle of particles('starred'))
        expect(particle).toHaveClass('reaction-particle');
      fireEvent.click(button('Like'));
      await advance(0);
      expect(button('Like')).toHaveAttribute('aria-pressed', 'true');
      fireEvent.click(button('Star'));
      await advance(1099);
      expect(button('Star')).toHaveAttribute('aria-pressed', 'true');
      expect(particles('starred')).toHaveLength(0);
      await advance(1);
      fireEvent.click(button('Star'));
      await advance(0);
      expect(button('Star')).toHaveAttribute('aria-pressed', 'false');
      expect(particles('starred')).toHaveLength(12);
      fireEvent.click(button('Star'));
      await advance(1199);
      expect(button('Star')).toHaveAttribute('aria-pressed', 'false');
      await advance(1);
      fireEvent.click(button('Star'));
      await advance(0);
      expect(button('Star')).toHaveAttribute('aria-pressed', 'true');
      await waitFor(() => {
        expect(sent).toEqual([
          { id: ids.a2025, body: { starred: true } },
          { id: ids.a2025, body: { liked: true } },
          { id: ids.a2025, body: { starred: false } },
          { id: ids.a2025, body: { starred: true } },
        ]);
      });
    });

    it('sends Like with a beat that shrinks the outline to a dot and grows it back red, and breaks the heart when it turns off, turning down a press until each ends', async () => {
      await openStory('/day/2026-11-11?year=2025');
      const heart = () => button('Like').querySelector('.reaction-icon') as SVGElement;
      const shards = () => button('Like').querySelectorAll('[data-shard]');

      fireEvent.click(button('Like'));
      await advance(175);

      expect(button('Like')).toHaveAttribute('aria-pressed', 'true');
      expect(heart().style.transform).toBe('scale(0.15)');
      expect(heart().style.color).toBe('var(--color-on-player)');
      await advance(175);
      expect(heart().style.transform).toBe('scale(1.2)');
      expect(heart().style.color).toBe('var(--color-player-like)');
      await advance(149);
      fireEvent.click(button('Like'));
      await advance(0);
      expect(button('Like')).toHaveAttribute('aria-pressed', 'true');
      await advance(1);
      expect(heart()).not.toHaveAttribute('style');
      expect(particles('liked')).toHaveLength(0);

      fireEvent.click(button('Like'));
      await advance(0);
      expect(button('Like')).toHaveAttribute('aria-pressed', 'false');
      expect([...shards()].map((shard) => shard.getAttribute('data-shard'))).toEqual([
        'left',
        'right',
      ]);
      await advance(999);
      fireEvent.click(button('Like'));
      await advance(0);
      expect(button('Like')).toHaveAttribute('aria-pressed', 'false');
      await advance(1 + finishedFrame);
      expect(shards()).toHaveLength(0);
      fireEvent.click(button('Like'));
      await advance(0);
      expect(button('Like')).toHaveAttribute('aria-pressed', 'true');
      await waitFor(() => {
        expect(sent).toEqual([
          { id: ids.a2025, body: { liked: true } },
          { id: ids.a2025, body: { liked: false } },
          { id: ids.a2025, body: { liked: true } },
        ]);
      });
    });

    it.each([
      ['reduced motion', reduceMotion],
      [
        'the switch off',
        () => {
          server.use(refreshSucceeds(sessionWith({ storyReactionsEnabled: false })));
        },
      ],
    ])('only changes the colour of Star and Like under %s', async (_, set) => {
      set();
      await openStory('/day/2026-11-11?year=2025');

      for (const [name, reaction] of [
        ['Star', 'starred'],
        ['Like', 'liked'],
      ] as const) {
        fireEvent.click(button(name));
        await advance(0);

        expect(button(name)).toHaveAttribute('aria-pressed', 'true');
        expect(button(name)).not.toHaveAttribute('data-reacts');
        expect(particles(reaction)).toHaveLength(0);
      }
    });
  });
});

describe('a day seen', () => {
  const seenCard = () => screen.findByRole('link', { name: 'On This Day, 11 Nov, seen' });
  let marked: string[];

  beforeEach(() => {
    marked = [];
    server.use(seenAnswers(marked));
  });

  async function backOnLanding() {
    fireEvent.click(button('Close'));
    await advance(0);
    expect(screen.queryByRole('dialog')).toBeNull();
  }

  it('shows the days the server reports seen, and a seen Today still opens its story', async () => {
    const seenOnServer = new Set(['2026-11-11', '2026-11-09']);
    const daysOf = (date: string) =>
      date < '2026-11-11' ? [yearGroup(2019, memory(ids.a2021, 2019))] : flashback.years;
    server.use(
      onThisDayAnswers(daysOf, (date) => seenOnServer.has(date)),
      recentDaysAnswers(recentDaysOf(daysOf, (date) => seenOnServer.has(date))),
    );
    const { container } = renderApp('/');

    const tray = await screen.findByRole('list', { name: 'Recent days' });
    expect(
      await within(tray).findByRole('link', { name: 'Yesterday, not seen yet' }),
    ).toBeVisible();
    expect(within(tray).getByRole('link', { name: '9 Nov, seen' })).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();

    fireEvent.click(await seenCard());

    expect(await screen.findByRole('dialog', { name: storyName })).toBeVisible();
  });

  it('is marked once the story shows its last memory, and greys on the landing screen', async () => {
    const { container } = await openStory('/day/2026-11-11?year=2021');
    await shown();
    expect(marked).toEqual([]);

    await advance(5000);
    await shown();
    await advance(60_000);

    expect(marked).toEqual(['2026-11-11']);
    await backOnLanding();
    expect(await seenCard()).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('stays grey when it cannot be saved, also once the landing screen reloads the day, and says nothing', async () => {
    server.use(seenAnswers(marked, () => problemResponse(503, 'unavailable')));
    await openStory('/day/2026-11-11?year=2021');
    fireEvent.click(button('Next'));
    await shown();
    expect(marked).toEqual(['2026-11-11']);
    const loads = flashback.requested.length;

    await backOnLanding();
    await waitFor(() => {
      expect(flashback.requested.length).toBeGreaterThan(loads);
    });
    await advance(0);

    expect(await seenCard()).toBeVisible();
    expect(screen.queryByText("Couldn't save")).toBeNull();
  });

  it('is marked as soon as a day of one memory opens', async () => {
    flashback.years = [yearGroup(2023, memory(ids.a2023, 2023))];

    await openStory('/day/2026-11-11?year=2023');

    await waitFor(() => {
      expect(marked).toEqual(['2026-11-11']);
    });
  });

  it('stays unseen when the story is left before its last memory', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    fireEvent.click(button('Next'));
    await shown();

    await backOnLanding();

    expect(await screen.findByRole('link', { name: landingName })).toBeVisible();
    expect(marked).toEqual([]);
  });

  it('stays grey when its last memory is starred', async () => {
    server.use(interactionAnswers([]));
    await openStory('/day/2026-11-11?year=2021');
    fireEvent.click(button('Next'));
    await shown();

    fireEvent.click(button('Star'));
    await advance(0);
    await backOnLanding();

    expect(await seenCard()).toBeVisible();
  });

  it('greys a recent day whose story reached its last memory', async () => {
    server.use(
      recentDaysAnswers(
        recentDaysOf((date) =>
          date === '2026-11-10' ? [yearGroup(2019, memory(ids.a2021, 2019))] : [],
        ),
      ),
      onThisDayAnswers((date) =>
        date === '2026-11-10' ? [yearGroup(2019, memory(ids.a2021, 2019))] : flashback.years,
      ),
    );
    await openLanding();
    fireEvent.click(await screen.findByRole('link', { name: 'Yesterday, not seen yet' }));
    await screen.findByRole('dialog', { name: 'Flashback from November 10' });
    await waitFor(() => {
      expect(marked).toEqual(['2026-11-10']);
    });

    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Close' }));

    expect(await screen.findByRole('link', { name: 'Yesterday, seen' })).toBeVisible();
    expect(screen.getByRole('link', { name: landingName })).toBeVisible();
  });

  it('greys the day at once, before the landing screen reloads it, and only that day', async () => {
    const oneMemory = (year: number) => [yearGroup(year, memory(ids.a2021, year))];
    const daysOf = (date: string) =>
      ({ '2026-11-10': oneMemory(2019), '2026-11-09': oneMemory(2018) })[date] ?? [];
    const reloads: { held?: Promise<void> } = {};
    server.use(
      recentDaysAnswers(async (window) => {
        await reloads.held;
        return recentDaysOf(daysOf)(window);
      }),
      onThisDayAnswers(async (date) => {
        await reloads.held;
        return date === '2026-11-11' ? flashback.years : daysOf(date);
      }),
    );
    await openLanding();
    await screen.findByRole('link', { name: '9 Nov, not seen yet' });
    fireEvent.click(screen.getByRole('link', { name: 'Yesterday, not seen yet' }));
    await screen.findByRole('dialog', { name: 'Flashback from November 10' });
    await waitFor(() => {
      expect(marked).toEqual(['2026-11-10']);
    });
    const held = hold();
    reloads.held = held.until;

    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Close' }));
    await advance(0);

    const badgeOf = (name: string) =>
      within(screen.getByRole('link', { name })).queryByTestId('unseen-badge');
    expect(badgeOf('Yesterday, seen')).toBeNull();
    expect(badgeOf('9 Nov, not seen yet')).not.toBeNull();
    expect(screen.getByRole('link', { name: landingName })).toBeVisible();
    held.release();
  });

  it("greys Today's card at once, before the landing screen reloads it", async () => {
    const reloads: { held?: Promise<void> } = {};
    server.use(
      onThisDayAnswers(async () => {
        await reloads.held;
        return flashback.years;
      }),
    );
    await openStory('/day/2026-11-11?year=2021');
    fireEvent.click(button('Next'));
    await shown();
    expect(marked).toEqual(['2026-11-11']);
    const held = hold();
    reloads.held = held.until;

    fireEvent.click(button('Close'));
    await advance(0);

    expect(screen.getByRole('link', { name: 'On This Day, 11 Nov, seen' })).toBeVisible();
    held.release();
  });

  it("shows the next user only the server's seen days", async () => {
    const noor = { ...miraSession.user, username: 'noor', email: 'noor@example.com' };
    server.use(
      seenAnswers(marked, () => problemResponse(503, 'unavailable')),
      logoutSucceeds(),
      loginRespondsWith(() =>
        HttpResponse.json({ ...miraSession, accessToken: 'token-noor', user: noor }),
      ),
    );
    await openStory('/day/2026-11-11?year=2021');
    fireEvent.click(button('Next'));
    await shown();
    await backOnLanding();
    expect(await seenCard()).toBeVisible();

    fireEvent.click(screen.getByRole('link', { name: 'Settings' }));
    await screen.findByRole('button', { name: 'Account' });
    signOutInSettings();
    await screen.findByLabelText('Username or email');
    signIn('noor');

    expect(await screen.findByRole('link', { name: landingName })).toBeVisible();
  });
});
