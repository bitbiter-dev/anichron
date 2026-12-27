import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { motions } from '../../test/reduced-motion';
import { miraSession, refreshSucceeds } from '../../test/handlers/auth';
import { hold } from '../../test/handlers/flashbacks';
import { undatedAnswers, undatedMemory } from '../../test/handlers/undated';
import { intoView, watchedMargins } from '../../test/intersections';
import { visitAnswers } from '../../test/handlers/library';
import { renderApp } from '../../test/render-app';
import { topBar } from '../../test/selecting';
import { server } from '../../test/server';
import { advance, user } from '../../test/time';

const id = (n: number) => `0199a1b2-c3d4-7e5f-8a9b-${String(n).padStart(12, '0')}`;
const modifiedOn = (day: number) => new Date(2022, 9, day, 12);
const tileName = (day: number, kind = 'Photo') => `${kind}, modified Oct ${String(day)}, 2022`;

function undated(n: number, overrides = {}) {
  return undatedMemory(id(n), modifiedOn(n), overrides);
}

type Item = ReturnType<typeof undated>;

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
  asked = [];
  vi.setSystemTime(new Date(2026, 10, 18, 10));
  server.use(refreshSucceeds());
});

const tile = (name: string) => screen.getByRole('button', { name });
const allTiles = () =>
  screen
    .getAllByRole('button', { name: /, modified /, hidden: true })
    .map((button) => button.getAttribute('aria-label'));
const viewer = () => screen.getByRole('dialog', { name: 'Undated' });
const caption = () => within(viewer()).getByText(/^Modified /);
const fails = () => HttpResponse.json({ status: 500 }, { status: 500 });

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
      /^These files have no date\.$/,
    );
    expect(await axeResults(document.body)).toHaveNoViolations();
    await user().click(document.body);
    expect(screen.queryByRole('dialog', { name: 'What is this?' })).toBeNull();
  });

  it('says only Nothing here yet. when the list is empty, with no count', async () => {
    server.use(onePage());
    const { container } = renderApp('/undated');

    expect(await screen.findByText('Nothing here yet.')).toBeVisible();
    expect(screen.getByRole('main')).toHaveTextContent(/^UndatedNothing here yet\.$/);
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

  it('offers no Hide, star or like, only its own controls', async () => {
    server.use(onePage(undated(30)));
    await openUndated();
    await openViewer(tileName(30));

    expect(
      within(viewer())
        .getAllByRole('button')
        .map((button) => button.getAttribute('aria-label')),
    ).toEqual(['Previous', 'Next', 'Close']);
    expect(viewer().querySelector('[data-floating]')).toBeNull();
  });

  it('closes on Esc, back to the grid', async () => {
    server.use(onePage(...three()));
    await openUndated();
    await openViewer(tileName(20));

    await user().keyboard('{Escape}');

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(allTiles()).toEqual([tileName(30), tileName(20), tileName(10)]);
  });
});

describe('only looking', () => {
  it('offers no Select', async () => {
    server.use(onePage(...three()));
    await openUndated();

    expect(within(topBar()).queryAllByRole('button')).toEqual([]);
    expect(screen.queryByRole('button', { name: 'Select' })).toBeNull();
  });

  it('starts no selection and shows no action bar on a long press', async () => {
    const touch = { pointerId: 1, isPrimary: true, button: 0, pointerType: 'touch' };
    server.use(onePage(...three()));
    await openUndated();

    fireEvent.pointerDown(tile(tileName(20)), touch);
    await advance(500);

    expect(screen.queryByRole('checkbox')).toBeNull();
    expect(document.querySelector('[data-floating="page"]')).toBeNull();
    expect(allTiles()).toEqual([tileName(30), tileName(20), tileName(10)]);
    fireEvent.pointerUp(document.body, touch);
  });

  it('opens the focused tile with Enter', async () => {
    server.use(onePage(...three()));
    await openUndated();
    act(() => {
      tile(tileName(10)).focus();
    });

    await user().keyboard('{Enter}');

    expect(caption()).toHaveTextContent('Modified Oct 10, 2022');
  });
});
