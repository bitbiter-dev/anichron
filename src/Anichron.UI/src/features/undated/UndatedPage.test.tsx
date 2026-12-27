import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { motions } from '../../test/reduced-motion';
import { miraSession, problemResponse, refreshSucceeds } from '../../test/handlers/auth';
import { type Interacted, interactionAnswers } from '../../test/handlers/assets';
import { hold } from '../../test/handlers/flashbacks';
import {
  hiddenAnswers,
  hiddenMemory,
  type HiddenSet,
  setHiddenAnswers,
} from '../../test/handlers/hidden';
import { undatedAnswers, undatedMemory } from '../../test/handlers/undated';
import { intoView, watchedMargins } from '../../test/intersections';
import { visitAnswers } from '../../test/handlers/library';
import { renderApp } from '../../test/render-app';
import { checkedTiles, startSelecting, tileGrid, topBar } from '../../test/selecting';
import { server } from '../../test/server';
import { advance, user } from '../../test/time';
import { toastsLeft } from '../../test/toasts';

const id = (n: number) => `0199a1b2-c3d4-7e5f-8a9b-${String(n).padStart(12, '0')}`;
const modifiedOn = (day: number) => new Date(2022, 9, day, 12);
const tileName = (day: number, kind = 'Photo') => `${kind}, modified Oct ${String(day)}, 2022`;

function undated(n: number, overrides = {}) {
  return undatedMemory(id(n), modifiedOn(n), overrides);
}

type Item = ReturnType<typeof undated>;

let sent: Interacted[];
let asked: (string | null)[];

const pageIndex = (after: string | null) => (after === null ? 0 : Number(after.slice(4)));

function pages(...all: Item[][]) {
  return undatedAnswers((after) => {
    asked.push(after);
    const index = pageIndex(after);
    return {
      items: all[index] ?? [],
      next: index + 1 < all.length ? `page${String(index + 1)}` : null,
      total: all.flat().length,
    };
  });
}

const onePage = (...items: Item[]) => pages(items);
const three = () => [undated(30), undated(20), undated(10)];

beforeEach(() => {
  sent = [];
  asked = [];
  vi.setSystemTime(new Date(2026, 10, 18, 10));
  server.use(refreshSucceeds(), interactionAnswers(sent));
});

const tile = (name: string) => screen.getByRole('button', { name });
const allTiles = () =>
  screen
    .getAllByRole('button', { name: /, modified /, hidden: true })
    .map((button) => button.getAttribute('aria-label'));
const viewer = () => screen.getByRole('dialog', { name: 'Undated' });
const caption = () => within(viewer()).getByText(/^Modified /);
const hide = () => user().click(within(viewer()).getByRole('button', { name: 'Hide' }));

async function openUndated() {
  const rendered = renderApp('/undated');
  await screen.findAllByRole('button', { name: /, modified / });
  return rendered;
}

async function openViewer(name: string) {
  await user().click(tile(name));
  return viewer();
}

describe('finding the screen', () => {
  it('is opened from its stack in Settings, and goes back to it', async () => {
    server.use(onePage(undated(1)));
    renderApp('/settings');

    await user().click(await screen.findByRole('link', { name: /^Undated, / }));

    expect(await screen.findByRole('heading', { level: 1, name: 'Undated' })).toBeVisible();
    await user().click(screen.getByRole('button', { name: 'Back' }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Settings' })).toBeVisible();
  });
});

describe('the title line', () => {
  it('shows the title, its info button right after it and the count at its end, with no title in the top bar', async () => {
    server.use(onePage(undated(1), undated(2)));
    const { container } = renderApp('/undated');

    const title = await screen.findByRole('heading', { level: 1, name: 'Undated' });
    await waitFor(() => {
      expect(title.parentElement).toHaveTextContent(/^Undated2$/);
    });
    expect(title.nextElementSibling).toBe(screen.getByRole('button', { name: 'What is this?' }));
    expect(title.parentElement?.lastElementChild).toHaveClass('tabular-nums');
    expect(within(screen.getByRole('banner')).queryByRole('heading')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('shows no count while the first page loads', async () => {
    const answer = hold();
    server.use(
      undatedAnswers(async () => {
        await answer.until;
        return { items: [undated(1)], next: null };
      }),
    );
    renderApp('/undated');

    const title = await screen.findByRole('heading', { level: 1, name: 'Undated' });
    expect(title.parentElement).toHaveTextContent(/^Undated$/);
    answer.release();
    await waitFor(() => {
      expect(title.parentElement).toHaveTextContent(/^Undated1$/);
    });
  });

  it('explains the list in a bubble from its info button, closed by a tap elsewhere', async () => {
    server.use(onePage(undated(1)));
    renderApp('/undated');

    await user().click(await screen.findByRole('button', { name: 'What is this?' }));

    expect(screen.getByRole('dialog', { name: 'What is this?' })).toHaveTextContent(
      "Their files don't say when they were taken, so no day can show them. Hide what you don't want to keep seeing here.",
    );
    expect(await axeResults(document.body)).toHaveNoViolations();
    await user().click(document.body);
    expect(screen.queryByRole('dialog', { name: 'What is this?' })).toBeNull();
  });

  it('says only Nothing here yet. when the list is empty, with no count and no Select', async () => {
    server.use(onePage());
    const { container } = renderApp('/undated');

    expect(await screen.findByText('Nothing here yet.')).toBeVisible();
    expect(screen.getByRole('main')).toHaveTextContent(/^UndatedNothing here yet\.$/);
    expect(screen.queryByRole('button', { name: 'Select' })).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });
});

describe('the visit', () => {
  it('is recorded once the first page arrives, once', async () => {
    const sent: string[] = [];
    server.use(visitAnswers(sent), onePage(undated(1)));
    renderApp('/undated');

    await screen.findByText('1');
    await waitFor(() => {
      expect(sent).toEqual(['undated']);
    });
    await advance(1000);
    expect(sent).toEqual(['undated']);
  });

  it('is not recorded when the first page fails', async () => {
    const sent: string[] = [];
    server.use(
      visitAnswers(sent),
      undatedAnswers(() => fails()),
    );
    renderApp('/undated');
    await advance(10_000);

    expect(await screen.findByRole('button', { name: 'Try again' })).toBeVisible();
    expect(sent).toEqual([]);
  });

  it('leaves the list in place when recording it fails', async () => {
    const sent: string[] = [];
    server.use(visitAnswers(sent, fails), onePage(undated(1)));
    renderApp('/undated');

    await waitFor(() => {
      expect(sent).toEqual(['undated']);
    });
    await advance(1000);
    expect(screen.getByRole('heading', { level: 1, name: 'Undated' })).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Try again' })).toBeNull();
  });
});

describe('the grid', () => {
  it('lists the memories as they come, newest modified first, each named by when it was modified', async () => {
    server.use(onePage(...three(), undated(5, { mediaType: 'LivePhoto' })));
    const { container } = await openUndated();

    expect(allTiles()).toEqual([
      tileName(30),
      tileName(20),
      tileName(10),
      tileName(5, 'Live Photo'),
    ]);
    expect(tile(tileName(5, 'Live Photo')).querySelector('svg')).toHaveClass('player-glass');
    expect(tile(tileName(30)).querySelector('svg')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('asks for them as the signed-in user', async () => {
    const bearers: (string | null)[] = [];
    server.use(
      undatedAnswers((_, bearer) => {
        bearers.push(bearer);
        return { items: three(), next: null };
      }),
    );
    await openUndated();

    expect(bearers).toEqual([`Bearer ${miraSession.accessToken}`]);
  });

  it.each(motions)(
    'is busy with a skeleton while the first page loads, and settles under %s',
    async (_, motion) => {
      motion();
      const answer = hold();
      server.use(
        undatedAnswers(async () => {
          await answer.until;
          return { items: [undated(30)], next: null };
        }),
      );
      renderApp('/undated');

      const main = await screen.findByRole('main');
      await advance(1000);
      expect(main).toHaveAttribute('aria-busy', 'true');
      expect(screen.queryByText('Nothing here yet.')).toBeNull();
      answer.release();
      expect(await screen.findByRole('button', { name: tileName(30) })).toBeVisible();
      expect(main).toHaveAttribute('aria-busy', 'false');
      expect(await axeResults(document.body)).toHaveNoViolations();
    },
  );

  it('offers Try again when the list cannot load', async () => {
    let fails = true;
    server.use(
      undatedAnswers(() =>
        fails
          ? HttpResponse.json({ status: 500 }, { status: 500 })
          : { items: [undated(30)], next: null },
      ),
    );
    renderApp('/undated');
    await advance(10_000);

    expect(await screen.findByText("Couldn't load your undated memories.")).toBeVisible();
    fails = false;
    await user().click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('button', { name: tileName(30) })).toBeVisible();
  });

  it('offers Try again at the end when the next page cannot load, keeping the grid', async () => {
    let failing = true;
    server.use(
      undatedAnswers((after) => {
        asked.push(after);
        if (after === null) return { items: [undated(30)], next: 'page1' };
        return failing
          ? HttpResponse.json({ status: 500 }, { status: 500 })
          : { items: [undated(20)], next: null };
      }),
    );
    intoView();
    const { container } = await openUndated();
    await advance(10_000);

    expect(await screen.findByText("Couldn't load more undated memories.")).toBeVisible();
    expect(screen.queryByText("Couldn't load your undated memories.")).toBeNull();
    expect(tile(tileName(30))).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();

    failing = false;
    await user().click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('button', { name: tileName(20) })).toBeVisible();
    expect(screen.queryByText("Couldn't load more undated memories.")).toBeNull();
  });

  it('loads the next page as the grid scrolls near its end, and stops after the last', async () => {
    server.use(pages([undated(30), undated(20)], [undated(10)], [undated(5)]));
    await openUndated();
    expect(watchedMargins()).toEqual(['0px 0px 800px 0px']);
    await advance(0);
    expect(asked).toEqual([null]);

    intoView();
    expect(await screen.findByRole('button', { name: tileName(10) })).toBeVisible();
    intoView();
    expect(await screen.findByRole('button', { name: tileName(5) })).toBeVisible();
    intoView();
    await advance(0);

    expect(asked).toEqual([null, 'page1', 'page2']);
    expect(allTiles()).toEqual([tileName(30), tileName(20), tileName(10), tileName(5)]);
  });

  it('forgets only its own list once left', async () => {
    server.use(onePage(undated(30)));
    const { router } = await openUndated();
    const { queryClient } = router.options.context;
    queryClient.setQueryData(['on-this-day', '2026-11-18'], { years: [] });

    await act(() => router.navigate({ to: '/settings' }));

    expect(queryClient.getQueryData(['undated'])).toBeUndefined();
    expect(queryClient.getQueryData(['on-this-day', '2026-11-18'])).toEqual({ years: [] });
  });

  it('asks again when the screen opens again', async () => {
    server.use(onePage(undated(30)));
    const { router } = await openUndated();

    await act(() => router.navigate({ to: '/settings' }));
    await act(() => router.navigate({ to: '/undated' }));

    await waitFor(() => {
      expect(asked).toEqual([null, null]);
    });
  });
});

describe('the viewer', () => {
  it('opens the tapped memory captioned with the local date it was modified, never when it was taken', async () => {
    server.use(onePage(...three()));
    const { container } = await openUndated();

    await openViewer(tileName(20));
    await advance(16);

    expect(caption()).toHaveTextContent('Modified Oct 20, 2022');
    expect(within(viewer()).queryByText(/taken/i)).toBeNull();
    expect(within(viewer()).getByRole('button', { name: 'Close' })).toHaveFocus();
    expect(await axeResults(container.ownerDocument.body)).toHaveNoViolations();
  });

  it('moves between the memories with the arrow keys', async () => {
    server.use(onePage(...three()));
    await openUndated();
    await openViewer(tileName(20));

    await user().keyboard('{ArrowRight}');

    expect(caption()).toHaveTextContent('Modified Oct 10, 2022');
  });

  it('moves on into the next page, fetched as it nears the end of what is loaded', async () => {
    server.use(
      pages([undated(30), undated(25), undated(20), undated(15), undated(10)], [undated(5)]),
    );
    await openUndated();
    await openViewer(tileName(30));
    expect(asked).toEqual([null]);

    await user().keyboard('{ArrowRight}');
    await advance(0);
    expect(asked).toEqual([null]);
    await user().keyboard('{ArrowRight}');
    await waitFor(() => {
      expect(asked).toEqual([null, 'page1']);
    });
    await waitFor(() => {
      expect(allTiles()).toHaveLength(6);
    });
    await user().keyboard('{ArrowRight}{ArrowRight}{ArrowRight}');
    expect(caption()).toHaveTextContent('Modified Oct 5, 2022');
  });

  it('offers only Hide, no star or like', async () => {
    server.use(onePage(undated(30)));
    await openUndated();
    await openViewer(tileName(30));

    expect(within(viewer()).getByRole('button', { name: 'Hide' })).toBeVisible();
    expect(within(viewer()).queryByRole('button', { name: 'Star' })).toBeNull();
    expect(within(viewer()).queryByRole('button', { name: 'Like' })).toBeNull();
  });
});

describe('hiding', () => {
  it.each(motions)(
    'takes the memory out at once, moves to the next, and offers Undo, under %s',
    async (_, motion) => {
      motion();
      server.use(onePage(...three()));
      const { container } = await openUndated();
      await openViewer(tileName(20));

      await hide();

      expect(caption()).toHaveTextContent('Modified Oct 10, 2022');
      await waitFor(() => {
        expect(allTiles()).toEqual([tileName(30), tileName(10)]);
      });
      expect(await screen.findByText('Memory hidden')).toBeVisible();
      await waitFor(() => {
        expect(sent).toEqual([{ id: id(20), body: { hidden: true } }]);
      });
      expect(await axeResults(container.ownerDocument.body)).toHaveNoViolations();
    },
  );

  it('puts the memory back in its place on Undo, unhiding it again', async () => {
    server.use(onePage(...three()));
    await openUndated();
    await openViewer(tileName(20));
    await hide();
    await user().keyboard('{Escape}');

    await user().click(await screen.findByRole('button', { name: 'Undo' }));

    expect(allTiles()).toEqual([tileName(30), tileName(20), tileName(10)]);
    await waitFor(() => {
      expect(sent).toEqual([
        { id: id(20), body: { hidden: true } },
        { id: id(20), body: { hidden: false } },
      ]);
    });
  });

  it('closes the viewer when the only memory left is hidden', async () => {
    server.use(onePage(undated(30)));
    await openUndated();
    await openViewer(tileName(30));

    await hide();

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(screen.getByText('Nothing here yet.')).toBeVisible();
  });

  it("puts the memory back with Couldn't save when the hide fails", async () => {
    server.use(
      onePage(...three()),
      interactionAnswers(sent, () => HttpResponse.json({ status: 500 }, { status: 500 })),
    );
    await openUndated();
    await openViewer(tileName(20));

    await hide();

    expect(await screen.findByText("Couldn't save")).toBeVisible();
    expect(allTiles()).toEqual([tileName(30), tileName(20), tileName(10)]);
    await toastsLeft();
    expect(screen.queryByText('Memory hidden')).toBeNull();
  });

  it('says the server is temporarily unavailable when the hide answers 503', async () => {
    server.use(
      onePage(...three()),
      interactionAnswers(sent, () => problemResponse(503, 'service_unavailable')),
    );
    await openUndated();
    await openViewer(tileName(20));

    await hide();

    expect(
      await screen.findByText('Anichron is temporarily unavailable. Try again shortly.'),
    ).toBeVisible();
    expect(allTiles()).toEqual([tileName(30), tileName(20), tileName(10)]);
  });

  it('lists the hidden memory in Hidden memories', async () => {
    const hiddenAt = new Date(2026, 10, 18, 10);
    let hiddenOnes: ReturnType<typeof hiddenMemory>[] = [];
    server.use(
      onePage(...three()),
      hiddenAnswers(() => ({ items: hiddenOnes, next: null })),
    );
    const { router } = await openUndated();
    await openViewer(tileName(20));
    await hide();
    await waitFor(() => {
      expect(sent).toHaveLength(1);
    });
    hiddenOnes = [hiddenMemory(id(20), hiddenAt, {}, null)];

    await act(() => router.navigate({ to: '/hidden' }));

    expect(await screen.findByRole('button', { name: 'Photo, undated' })).toBeVisible();
  });
});

const box = (day: number) => screen.getByRole('checkbox', { name: tileName(day) });
const selectionBar = () => screen.queryByRole('button', { name: /^Hide \d+$/ });
const toast = (text: string) => screen.findByText(text);
const fails = () => HttpResponse.json({ status: 500 }, { status: 500 });
const five = () => [30, 25, 20, 15, 10].map((n) => undated(n));

async function hideSelected() {
  await user().click(selectionBar() as HTMLElement);
}

function many(count: number) {
  return Array.from({ length: count }, (_, index) => undatedMemory(id(index + 1), modifiedOn(12)));
}

describe('selecting undated memories', () => {
  it('turns on from Select in the top bar and off from Cancel', async () => {
    server.use(onePage(...five()));
    const { container } = await openUndated();

    await startSelecting();

    expect(
      within(topBar())
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['Select all', 'Cancel']);
    expect(box(30)).not.toBeChecked();
    expect(selectionBar()).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();

    await user().click(within(topBar()).getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('checkbox')).toBeNull();
    expect(tile(tileName(30))).toBeVisible();
  });

  it('offers no Select while nothing is undated', async () => {
    server.use(onePage());
    renderApp('/undated');
    expect(await screen.findByText('Nothing here yet.')).toBeVisible();

    expect(within(topBar()).queryByRole('button', { name: 'Select' })).toBeNull();
  });

  it('toggles a tile on tap instead of opening it, with Hide and the count at the bottom, announced', async () => {
    server.use(onePage(...five()));
    const { container } = await openUndated();
    await startSelecting();

    await user().click(box(30));
    await user().click(box(20));
    expect(checkedTiles()).toEqual([tileName(30), tileName(20)]);
    expect(selectionBar()).toHaveTextContent('Hide 2');
    expect(screen.getByText('2 memories selected')).toHaveAttribute('aria-live', 'polite');
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('selects a range with Shift', async () => {
    server.use(onePage(...five()));
    await openUndated();
    await startSelecting();

    const typing = user();
    await typing.click(box(25));
    await typing.keyboard('{Shift>}');
    await typing.click(box(15));
    await typing.keyboard('{/Shift}');

    expect(checkedTiles()).toEqual([25, 20, 15].map((day) => tileName(day)));
  });

  it('asks before Select all loads the rest, with the total, then selects them all', async () => {
    server.use(pages([undated(30), undated(20)], [undated(10)]));
    await openUndated();
    await startSelecting();

    await user().click(within(topBar()).getByRole('button', { name: 'Select all' }));
    const dialog = screen.getByRole('dialog', { name: 'Select all 3?' });
    expect(dialog).toHaveTextContent('1 more needs to load first.');
    await user().click(within(dialog).getByRole('button', { name: 'Load and select' }));

    await waitFor(() => {
      expect(checkedTiles()).toEqual([30, 20, 10].map((day) => tileName(day)));
    });
    expect(selectionBar()).toHaveTextContent('Hide 3');
  });

  it('turns select mode on from a long press, with the tile selected', async () => {
    server.use(onePage(...five()));
    await openUndated();

    fireEvent.pointerDown(tile(tileName(25)), {
      pointerId: 1,
      isPrimary: true,
      button: 0,
      pointerType: 'touch',
    });
    await advance(500);
    fireEvent.pointerUp(document.body, {
      pointerId: 1,
      isPrimary: true,
      button: 0,
      pointerType: 'touch',
    });
    await advance(100);

    expect(checkedTiles()).toEqual([tileName(25)]);
    expect(screen.queryByRole('dialog')).toBeNull();
  });
});

describe('painting a run of tiles', () => {
  const onPlace = tileGrid(3, 100);
  const onTile = (day: number) => onPlace([30, 25, 20, 15, 10].indexOf(day));

  it('selects every tile from where a mouse drag starts to where it is', async () => {
    server.use(onePage(...five()));
    await openUndated();
    await startSelecting();

    fireEvent.pointerDown(box(25), onTile(25));
    fireEvent.pointerMove(document.body, onTile(20));
    fireEvent.pointerMove(document.body, onTile(10));
    fireEvent.pointerUp(document.body, onTile(10));

    expect(checkedTiles()).toEqual([25, 20, 15, 10].map((day) => tileName(day)));
  });
});

describe('hiding several', () => {
  let changed: HiddenSet[];

  beforeEach(() => {
    changed = [];
  });

  it.each(motions)(
    'settles with the hidden memories gone, then back in their places on Undo, under %s',
    async (_, motion) => {
      motion();
      server.use(onePage(...five()), setHiddenAnswers(changed));
      const { container } = await openUndated();
      await startSelecting();
      await user().click(box(25));
      await user().click(box(15));

      await hideSelected();

      await waitFor(() => {
        expect(allTiles()).toEqual([30, 20, 10].map((day) => tileName(day)));
      });
      expect(await axeResults(container)).toHaveNoViolations();

      await user().click(await screen.findByRole('button', { name: 'Undo' }));

      await waitFor(() => {
        expect(allTiles()).toEqual([30, 25, 20, 15, 10].map((day) => tileName(day)));
      });
      expect(await axeResults(container)).toHaveNoViolations();
    },
  );

  it('takes them out at once without asking, hides them, ends select mode and offers Undo', async () => {
    let answer = (): void => undefined;
    const answered = new Promise<void>((resolve) => {
      answer = resolve;
    });
    server.use(
      onePage(...five()),
      setHiddenAnswers(changed, async ({ ids }) => {
        await answered;
        return ids;
      }),
    );
    const { container } = await openUndated();
    await startSelecting();
    await user().click(box(25));
    await user().click(box(15));

    await hideSelected();

    expect(screen.queryByRole('dialog')).toBeNull();
    await waitFor(() => {
      expect(
        screen.getAllByRole('checkbox').map((tile) => tile.getAttribute('aria-label')),
      ).toEqual([30, 20, 10].map((day) => tileName(day)));
    });
    answer();
    expect(await toast('2 memories hidden')).toBeVisible();
    expect(changed).toEqual([{ ids: [id(25), id(15)], hidden: true }]);
    expect(screen.queryByRole('checkbox')).toBeNull();
    expect(allTiles()).toEqual([30, 20, 10].map((day) => tileName(day)));
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('puts them back in their places on Undo, unhiding them again', async () => {
    server.use(onePage(...five()), setHiddenAnswers(changed));
    await openUndated();
    await startSelecting();
    await user().click(box(25));
    await user().click(box(15));
    await hideSelected();

    await user().click(await screen.findByRole('button', { name: 'Undo' }));

    expect(allTiles()).toEqual([30, 25, 20, 15, 10].map((day) => tileName(day)));
    await waitFor(() => {
      expect(changed).toEqual([
        { ids: [id(25), id(15)], hidden: true },
        { ids: [id(25), id(15)], hidden: false },
      ]);
    });
  });

  it('offers Undo for them only, one hidden before staying hidden', async () => {
    server.use(onePage(...five()), setHiddenAnswers(changed));
    await openUndated();
    await openViewer(tileName(30));
    await hide();
    await user().keyboard('{Escape}');
    await startSelecting();
    await user().click(box(25));
    await user().click(box(15));
    await hideSelected();
    expect(await toast('2 memories hidden')).toBeVisible();
    await toastsLeft();

    await user().click(screen.getByRole('button', { name: 'Undo' }));

    await waitFor(() => {
      expect(allTiles()).toEqual([25, 20, 15, 10].map((day) => tileName(day)));
    });
    await waitFor(() => {
      expect(changed).toEqual([
        { ids: [id(25), id(15)], hidden: true },
        { ids: [id(25), id(15)], hidden: false },
      ]);
    });
    expect(sent).toEqual([{ id: id(30), body: { hidden: true } }]);
  });

  it('takes them out again, counting them, when Undo fails', async () => {
    server.use(
      onePage(...five()),
      setHiddenAnswers(changed, ({ ids, hidden }) => (hidden ? ids : fails())),
    );
    await openUndated();
    await startSelecting();
    await user().click(box(25));
    await hideSelected();

    await user().click(await screen.findByRole('button', { name: 'Undo' }));

    expect(await toast("Couldn't save 1 memory. Try again.")).toBeVisible();
    await waitFor(() => {
      expect(allTiles()).toEqual([30, 20, 15, 10].map((day) => tileName(day)));
    });
  });

  it('keeps out what the server skipped, counting only what it hid', async () => {
    server.use(
      onePage(...five()),
      setHiddenAnswers(changed, ({ ids }) => ids.slice(0, 1)),
    );
    await openUndated();
    await startSelecting();
    await user().click(box(25));
    await user().click(box(15));

    await hideSelected();

    expect(await toast('1 memory hidden')).toBeVisible();
    expect(allTiles()).toEqual([30, 20, 10].map((day) => tileName(day)));
  });

  it('counts in Select all only what is still undated after a hide', async () => {
    server.use(
      pages([undated(30), undated(25), undated(20)], [undated(10)]),
      setHiddenAnswers(changed),
    );
    await openUndated();
    await startSelecting();
    await user().click(box(30));
    await hideSelected();
    expect(await toast('1 memory hidden')).toBeVisible();
    await startSelecting();

    await user().click(within(topBar()).getByRole('button', { name: 'Select all' }));

    const dialog = screen.getByRole('dialog', { name: 'Select all 3?' });
    expect(dialog).toHaveTextContent('1 more needs to load first.');
  });

  it('lists them in Hidden memories', async () => {
    const hiddenAt = new Date(2026, 10, 18, 10);
    let hiddenOnes: ReturnType<typeof hiddenMemory>[] = [];
    server.use(
      onePage(...five()),
      setHiddenAnswers(changed),
      hiddenAnswers(() => ({ items: hiddenOnes, next: null })),
    );
    const { router } = await openUndated();
    await startSelecting();
    await user().click(box(25));
    await user().click(box(15));
    await hideSelected();
    expect(await toast('2 memories hidden')).toBeVisible();
    hiddenOnes = [25, 15].map((n) => hiddenMemory(id(n), hiddenAt, {}, null));

    await act(() => router.navigate({ to: '/hidden' }));

    expect(await screen.findAllByRole('button', { name: 'Photo, undated' })).toHaveLength(2);
  });

  it('sends more than a thousand in parts of a thousand, one after another', async () => {
    const all = many(1001);
    server.use(onePage(...all), setHiddenAnswers(changed));
    await openUndated();
    await startSelecting();
    await user().click(within(topBar()).getByRole('button', { name: 'Select all' }));
    expect(selectionBar()).toHaveTextContent('Hide 1001');

    await hideSelected();

    expect(await toast('1001 memories hidden')).toBeVisible();
    expect(changed.map(({ ids }) => ids.length)).toEqual([1000, 1]);
    expect(changed.flatMap(({ ids }) => ids)).toEqual(all.map(({ asset }) => asset.id));
    expect(screen.getByText('Nothing here yet.')).toBeVisible();
  }, 30_000);

  it('stops at a failed part, keeping the rest in the grid and selected', async () => {
    const all = many(1002);
    server.use(
      onePage(...all),
      setHiddenAnswers(changed, ({ ids }) => (changed.length === 1 ? ids : fails())),
    );
    await openUndated();
    await startSelecting();
    await user().click(within(topBar()).getByRole('button', { name: 'Select all' }));

    await hideSelected();

    expect(await toast("Couldn't hide 2 memories. Try again.")).toBeVisible();
    expect(await toast('1000 memories hidden')).toBeVisible();
    expect(changed.map(({ ids }) => ids.length)).toEqual([1000, 2]);
    expect(checkedTiles()).toHaveLength(2);
    expect(selectionBar()).toHaveTextContent('Hide 2');
  }, 30_000);

  it('keeps everything in the grid and selected, saying so, when the first part fails', async () => {
    server.use(
      onePage(...five()),
      setHiddenAnswers(changed, () => fails()),
    );
    await openUndated();
    await startSelecting();
    await user().click(box(25));

    await hideSelected();

    expect(await toast("Couldn't hide 1 memory. Try again.")).toBeVisible();
    expect(checkedTiles()).toEqual([tileName(25)]);
    expect(screen.queryByText(/hidden$/)).toBeNull();
  });

  it('says the server is temporarily unavailable when it answers 503 on a full failure', async () => {
    server.use(
      onePage(...five()),
      setHiddenAnswers(changed, () => problemResponse(503, 'service_unavailable')),
    );
    const { container } = await openUndated();
    await startSelecting();
    await user().click(box(25));

    await hideSelected();

    expect(await toast('Anichron is temporarily unavailable. Try again shortly.')).toBeVisible();
    expect(checkedTiles()).toEqual([tileName(25)]);
    expect(await axeResults(container)).toHaveNoViolations();
  });
});
