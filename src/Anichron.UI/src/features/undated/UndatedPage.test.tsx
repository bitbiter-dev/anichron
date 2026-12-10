import { act, screen, waitFor, within } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { problemResponse, refreshSucceeds } from '../../test/handlers/auth';
import { type Interacted, interactionAnswers } from '../../test/handlers/assets';
import { hold } from '../../test/handlers/flashbacks';
import { hiddenAnswers, hiddenMemory } from '../../test/handlers/hidden';
import { undatedAnswers, undatedMemory } from '../../test/handlers/undated';
import { intoView, watchedMargins } from '../../test/intersections';
import { renderApp } from '../../test/render-app';
import { server } from '../../test/server';
import { advance, user } from '../../test/time';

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
  it('is linked from Settings after Removed, and goes back to it', async () => {
    server.use(onePage(undated(30)));
    renderApp('/settings');
    const library = await screen.findByRole('region', { name: 'Library' });

    expect(
      within(library)
        .getAllByRole('link')
        .map((link) => link.textContent),
    ).toEqual(['Hidden memories', 'Removed memories', 'Undated']);
    await user().click(within(library).getByRole('link', { name: 'Undated' }));

    expect(await screen.findByRole('heading', { level: 1, name: 'Undated' })).toBeVisible();
    expect(await screen.findByRole('button', { name: tileName(30) })).toBeVisible();
    await user().click(screen.getByRole('button', { name: 'Back' }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Settings' })).toBeVisible();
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

  it('says Nothing undated, with what lands here, when there are none', async () => {
    server.use(onePage());
    const { container } = renderApp('/undated');

    expect(await screen.findByText('Nothing undated')).toBeVisible();
    expect(
      screen.getByText('Photos and videos whose files record no capture date show up here.'),
    ).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('is busy with a skeleton while the first page loads', async () => {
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
    expect(screen.queryByText('Nothing undated')).toBeNull();
    answer.release();
    expect(await screen.findByRole('button', { name: tileName(30) })).toBeVisible();
    expect(main).toHaveAttribute('aria-busy', 'false');
  });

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
  it('takes the memory out at once, moves to the next, and offers Undo', async () => {
    server.use(onePage(...three()));
    const { container } = await openUndated();
    await openViewer(tileName(20));

    await hide();

    expect(caption()).toHaveTextContent('Modified Oct 10, 2022');
    expect(allTiles()).toEqual([tileName(30), tileName(10)]);
    expect(await screen.findByText('Memory hidden')).toBeVisible();
    await waitFor(() => {
      expect(sent).toEqual([{ id: id(20), body: { hidden: true } }]);
    });
    expect(await axeResults(container.ownerDocument.body)).toHaveNoViolations();
  });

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
    expect(screen.getByText('Nothing undated')).toBeVisible();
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
    hiddenOnes = [hiddenMemory(id(20), hiddenAt, { year: null, month: null, day: null })];

    await act(() => router.navigate({ to: '/hidden' }));

    expect(await screen.findByRole('button', { name: 'Photo, undated' })).toBeVisible();
  });
});
