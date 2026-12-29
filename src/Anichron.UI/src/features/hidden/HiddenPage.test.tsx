import { paintsBlurhashes } from '../../test/canvas';
import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { holdExits } from '../../test/exits';
import { axeResults } from '../../test/axe';
import { motions } from '../../test/reduced-motion';
import { problemResponse, refreshSucceeds } from '../../test/handlers/auth';
import { type Interacted, interactionAnswers } from '../../test/handlers/assets';
import { fakeDisplay } from '../../test/display';
import { hold, memory, proxyPath, proxyUrl } from '../../test/handlers/flashbacks';
import {
  hiddenAnswers,
  hiddenMemory,
  type HiddenSet,
  setHiddenAnswers,
} from '../../test/handlers/hidden';
import { drag, swipe } from '../../test/drag';
import { listen } from '../../shared/listen';
import { secondFinger } from '../../test/second-finger';
import { keptSource } from '../../test/object-urls';
import { proxyAnswers, stalledProxy } from '../../test/handlers/proxies';
import { intoView, outOfViewFromNow, watchedMargins } from '../../test/intersections';
import { visitAnswers } from '../../test/handlers/library';
import { undatedAnswers, undatedMemory } from '../../test/handlers/undated';
import { renderApp } from '../../test/render-app';
import { checkedTiles, startSelecting, tileGrid, selectRow } from '../../test/selecting';
import { server } from '../../test/server';
import { advance, user } from '../../test/time';
import { toastsLeft } from '../../test/toasts';

const id = (n: number) => `0199a1b2-c3d4-7e5f-8a9b-${String(n).padStart(12, '0')}`;
const at = (month: number, day: number, hour = 9, year = 2026) =>
  new Date(year, month - 1, day, hour);
const takenOn = (day: number) => ({ year: 2019, month: 11, day });
const tileName = (day: number, kind = 'Photo') => `${kind}, taken Nov ${String(day)}, 2019`;

function hidden(n: number, when: Date, overrides = {}, taken: TakenOn | null = takenOn(n)) {
  return hiddenMemory(id(n), when, overrides, taken);
}

type TakenOn = ReturnType<typeof takenOn>;

type Item = ReturnType<typeof hidden>;

function onePage(...items: Item[]) {
  return hiddenAnswers(() => ({ items, next: null }));
}

let sent: Interacted[];
let asked: (string | null)[];

const pageIndex = (after: string | null) => (after === null ? 0 : Number(after.slice(4)));

function pageOf(all: Item[][], index: number) {
  return {
    items: all[index] ?? [],
    next: index + 1 < all.length ? `page${String(index + 1)}` : null,
    total: all.flat().length,
  };
}

function pages(...all: Item[][]) {
  return hiddenAnswers((after) => {
    asked.push(after);
    return pageOf(all, pageIndex(after));
  });
}

function laterPagesAfter(gate: Promise<void>, ...all: Item[][]) {
  return hiddenAnswers(async (after) => {
    asked.push(after);
    const index = pageIndex(after);
    if (index > 0) await gate;
    return pageOf(all, index);
  });
}

const firstFive = () => [1, 2, 3, 4, 5].map((n) => hidden(n, at(11, 18, 10 - n)));

beforeEach(() => {
  sent = [];
  asked = [];
  vi.setSystemTime(at(11, 18, 10));
  server.use(refreshSucceeds(), interactionAnswers(sent));
});

const headings = () =>
  screen.getAllByRole('heading', { level: 2 }).map((heading) => heading.textContent);
const tile = (name: string) => screen.getByRole('button', { name });
const tilesIn = (heading: string) =>
  within(screen.getByRole('region', { name: heading }))
    .getAllByRole('button')
    .map((button) => button.getAttribute('aria-label'));
const allTiles = () =>
  screen
    .getAllByRole('button', { name: /, taken /, hidden: true })
    .map((button) => button.getAttribute('aria-label'));
const viewer = () => screen.getByRole('dialog', { name: 'Hidden memories' });
const caption = () => within(viewer()).getByText(/^Taken /);
const fromMemory = (image: HTMLImageElement) =>
  image.getAttribute('src')?.match(/^memory:(.*)$/)?.[1] ?? null;

async function openHidden() {
  const rendered = renderApp('/hidden');
  await screen.findAllByRole('button', { name: /, taken / });
  return rendered;
}

async function openViewer(name: string) {
  await user().click(tile(name));
  return viewer();
}

describe('finding the screen', () => {
  it('is opened from its stack in Settings, and goes back to it', async () => {
    server.use(onePage(hidden(1, at(11, 18))));
    renderApp('/settings');

    await user().click(await screen.findByRole('link', { name: /^Hidden, / }));

    expect(await screen.findByRole('heading', { level: 1, name: 'Hidden memories' })).toBeVisible();
    await user().click(screen.getByRole('button', { name: 'Back' }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Settings' })).toBeVisible();
  });
});

describe('the title line', () => {
  it('shows the title, its info button right after it and the count at its end, with no top bar', async () => {
    server.use(onePage(hidden(1, at(11, 18)), hidden(2, at(11, 18))));
    const { container } = renderApp('/hidden');

    const title = await screen.findByRole('heading', { level: 1, name: 'Hidden memories' });
    await waitFor(() => {
      expect(title.parentElement).toHaveTextContent(/^Hidden memories2$/);
    });
    expect(title.nextElementSibling).toBe(screen.getByRole('button', { name: 'What is this?' }));
    expect(title.parentElement?.lastElementChild).toHaveClass('tabular-nums');
    expect(screen.queryByRole('banner')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('shows no count while the first page loads', async () => {
    const answer = hold();
    server.use(
      hiddenAnswers(async () => {
        await answer.until;
        return { items: [hidden(1, at(11, 18))], next: null };
      }),
    );
    renderApp('/hidden');

    const title = await screen.findByRole('heading', { level: 1, name: 'Hidden memories' });
    expect(title.parentElement).toHaveTextContent(/^Hidden memories$/);
    answer.release();
    await waitFor(() => {
      expect(title.parentElement).toHaveTextContent(/^Hidden memories1$/);
    });
  });

  it.each(motions)(
    'explains the list in a bubble from its info button, closed by a tap elsewhere, under %s',
    async (_, motion) => {
      motion();
      server.use(onePage(hidden(1, at(11, 18))));
      renderApp('/hidden');

      await user().click(await screen.findByRole('button', { name: 'What is this?' }));

      expect(screen.getByRole('dialog', { name: 'What is this?' })).toHaveTextContent(
        'What you hide in a story is kept here, out of every story. Open one to unhide it.',
      );
      expect(await axeResults(document.body)).toHaveNoViolations();
      await user().click(document.body);
      expect(screen.queryByRole('dialog', { name: 'What is this?' })).toBeNull();
      expect(await axeResults(document.body)).toHaveNoViolations();
    },
  );

  it('says only Nothing here yet. when the list is empty, with no count and no Select', async () => {
    server.use(onePage());
    const { container } = renderApp('/hidden');

    expect(await screen.findByText('Nothing here yet.')).toBeVisible();
    expect(screen.getByRole('main')).toHaveTextContent(/^Hidden memoriesNothing here yet\.$/);
    expect(screen.queryByRole('button', { name: 'Select' })).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });
});

describe('the visit', () => {
  it('is never recorded, since Hidden has no badge', async () => {
    const sent: string[] = [];
    server.use(visitAnswers(sent), onePage(hidden(1, at(11, 18))));
    renderApp('/hidden');

    await screen.findByText('1');
    await advance(1000);
    expect(sent).toEqual([]);
  });
});

describe('the grid', () => {
  it('lists the newest hidden first, under headings by when each was hidden', async () => {
    server.use(
      onePage(
        hidden(1, at(11, 18, 9)),
        hidden(2, at(11, 18, 0)),
        hidden(3, at(11, 16, 0)),
        hidden(4, at(11, 15, 23)),
        hidden(5, at(11, 1, 0)),
        hidden(6, at(10, 31, 23)),
        hidden(7, at(10, 2)),
        hidden(8, at(12, 25, 9, 2025)),
      ),
    );
    const { container } = await openHidden();

    expect(headings()).toEqual([
      'Today',
      'This week',
      'This month',
      'October 2026',
      'December 2025',
    ]);
    expect(tilesIn('Today')).toEqual([tileName(1), tileName(2)]);
    expect(tilesIn('This week')).toEqual([tileName(3)]);
    expect(tilesIn('This month')).toEqual([tileName(4), tileName(5)]);
    expect(tilesIn('October 2026')).toEqual([tileName(6), tileName(7)]);
    expect(tilesIn('December 2025')).toEqual([tileName(8)]);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('keeps a week that began last month as This week, and starts it on Monday', async () => {
    vi.setSystemTime(at(12, 1, 10));
    server.use(onePage(hidden(1, at(11, 30, 0)), hidden(2, at(11, 29, 23))));
    await openHidden();

    expect(headings()).toEqual(['This week', 'November 2026']);
  });

  it('names Sunday as this week when the week has just ended', async () => {
    vi.setSystemTime(at(11, 22, 10));
    server.use(onePage(hidden(1, at(11, 16, 0)), hidden(2, at(11, 15, 23))));
    await openHidden();

    expect(headings()).toEqual(['This week', 'This month']);
  });

  it('shows each thumbnail over its BlurHash, a Live Photo with its badge, and a video by its poster', async () => {
    paintsBlurhashes();
    server.use(
      onePage(
        hidden(1, at(11, 18), { blurhash: 'LEHV6nWB2yk8pyo0adR*.7kCMdnj' }),
        hidden(2, at(11, 17), {
          mediaType: 'LivePhoto',
          livePhotoVideoUrl: 'proxies/mov/video?v=1',
        }),
        hidden(3, at(11, 16), {
          mediaType: 'Video',
          proxies: {
            thumbnail: `proxies/${id(3)}/thumbnail?v=0123456789abcdef`,
            preview: null,
            video: `proxies/${id(3)}/video?v=0123456789abcdef`,
          },
        }),
      ),
    );
    await openHidden();

    const photo = tile(tileName(1));
    expect(photo.querySelector('canvas')).not.toBeNull();
    fireEvent.load(photo.querySelector('img') as HTMLImageElement);
    await advance(0);
    expect(photo.querySelector('canvas')).toBeNull();
    const live = tile(tileName(2, 'Live Photo'));
    expect(live.querySelector('svg')).toHaveClass('text-on-player', 'player-glass');
    expect(tile(tileName(1)).querySelector('svg')).toBeNull();
    const video = tile(tileName(3, 'Video'));
    expect(video.querySelector('img')).toHaveAttribute('src', proxyUrl(id(3), 'thumbnail'));
    expect(video.querySelector('video')).toBeNull();
  });

  it('shows a burst frame alone, without the count of other frames', async () => {
    server.use(onePage(hidden(1, at(11, 18), { burst: null })));
    await openHidden();

    expect(within(tile(tileName(1))).queryByText(/^\+/)).toBeNull();
  });

  it('is busy with a skeleton while the first page loads', async () => {
    const answer = hold();
    server.use(
      hiddenAnswers(async () => {
        await answer.until;
        return { items: [hidden(1, at(11, 18))], next: null };
      }),
    );
    renderApp('/hidden');

    const main = await screen.findByRole('main');
    await advance(1000);
    expect(main).toHaveAttribute('aria-busy', 'true');
    expect(main.querySelector('[class*=" -mb-["]')).not.toBeNull();
    expect(screen.queryByRole('button', { name: tileName(1) })).toBeNull();
    answer.release();
    expect(await screen.findByRole('button', { name: tileName(1) })).toBeVisible();
    expect(main).toHaveAttribute('aria-busy', 'false');
  });

  it('offers Try again when the list cannot load', async () => {
    let fails = true;
    server.use(
      hiddenAnswers(() =>
        fails
          ? HttpResponse.json({ status: 500 }, { status: 500 })
          : { items: [hidden(1, at(11, 18))], next: null },
      ),
    );
    renderApp('/hidden');
    await advance(10_000);

    expect(await screen.findByText("Couldn't load your hidden memories.")).toBeVisible();
    fails = false;
    await user().click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('button', { name: tileName(1) })).toBeVisible();
  });

  it('loads more without a scroll while the grid is too short to fill the screen', async () => {
    server.use(pages([hidden(1, at(11, 18))], [hidden(2, at(11, 17))]));
    intoView();
    await openHidden();

    expect(await screen.findByRole('button', { name: tileName(2) })).toBeVisible();
    expect(asked).toEqual([null, 'page1']);
  });

  it('loads the next page as the grid scrolls near its end, and stops after the last', async () => {
    server.use(
      pages(
        [hidden(1, at(11, 18)), hidden(2, at(11, 17))],
        [hidden(3, at(11, 16))],
        [hidden(4, at(11, 15))],
      ),
    );
    await openHidden();
    expect(asked).toEqual([null]);

    expect(watchedMargins()).toEqual(['0px 0px 800px 0px']);
    await advance(0);
    expect(asked).toEqual([null]);

    intoView();
    expect(await screen.findByRole('button', { name: tileName(3) })).toBeVisible();
    intoView();
    expect(await screen.findByRole('button', { name: tileName(4) })).toBeVisible();
    intoView();
    await advance(0);

    expect(asked).toEqual([null, 'page1', 'page2']);
    expect(allTiles()).toEqual([tileName(1), tileName(2), tileName(3), tileName(4)]);
  });

  it('asks for nothing more when a page arrives with the end of the grid out of view', async () => {
    const next = hold();
    server.use(
      laterPagesAfter(
        next.until,
        [hidden(1, at(11, 18))],
        [hidden(2, at(11, 17))],
        [hidden(3, at(11, 16))],
      ),
    );
    intoView();
    await openHidden();
    await advance(0);
    expect(asked).toEqual([null, 'page1']);

    outOfViewFromNow();
    next.release();
    expect(await screen.findByRole('button', { name: tileName(2) })).toBeVisible();
    await advance(0);

    expect(asked).toEqual([null, 'page1']);
  });

  it('offers Try again at the end when the next page cannot load, keeping the grid', async () => {
    let failing = true;
    server.use(
      hiddenAnswers((after) => {
        asked.push(after);
        if (after === null) return { items: [hidden(1, at(11, 18))], next: 'page1' };
        return failing
          ? HttpResponse.json({ status: 500 }, { status: 500 })
          : { items: [hidden(2, at(11, 17))], next: null };
      }),
    );
    intoView();
    const { container } = await openHidden();
    await advance(10_000);

    expect(await screen.findByText("Couldn't load more hidden memories.")).toBeVisible();
    expect(screen.queryByText("Couldn't load your hidden memories.")).toBeNull();
    expect(tile(tileName(1))).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();

    failing = false;
    await user().click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('button', { name: tileName(2) })).toBeVisible();
    expect(screen.queryByText("Couldn't load more hidden memories.")).toBeNull();
  });

  it('does not retry the next page on its own once it cannot load', async () => {
    server.use(
      hiddenAnswers((after) => {
        asked.push(after);
        return after === null
          ? { items: [hidden(1, at(11, 18))], next: 'page1' }
          : HttpResponse.json({ status: 500 }, { status: 500 });
      }),
    );
    intoView();
    await openHidden();
    await advance(10_000);
    const tries = asked.length;
    expect(tries).toBeGreaterThan(1);

    intoView();
    await openViewer(tileName(1));
    await advance(10_000);

    expect(asked).toHaveLength(tries);
  });
});

const shown = (name = 'Photo') => within(viewer()).getByRole('img', { name });
const shownImage = (name = 'Photo') => shown(name).querySelector('img');
const zone = (name: 'Previous' | 'Next') => within(viewer()).getByRole('button', { name });
const middle = () => zone('Previous').nextElementSibling as HTMLElement;
const track = () => middle().parentElement?.previousElementSibling as HTMLElement;
const card = () => middle().parentElement?.parentElement as HTMLElement;
const neighbours = () =>
  [...track().querySelectorAll('[inert]')].map(
    (neighbour) => neighbour.querySelector('img')?.getAttribute('src') ?? null,
  );

async function arrives(name = 'Photo') {
  await waitFor(() => {
    expect(shownImage(name)).not.toBeNull();
  });
  return shownImage(name) as HTMLImageElement;
}

describe('the viewer', () => {
  it('opens the tapped memory full screen with when it was taken and hidden', async () => {
    server.use(onePage(hidden(1, at(11, 18, 8)), hidden(12, at(11, 15)), hidden(3, at(10, 1))));
    const { container } = await openHidden();

    await openViewer(tileName(12));
    await advance(16);

    expect(caption()).toHaveTextContent('Taken Nov 12, 2019 · Hidden 3 days ago');
    expect(within(viewer()).getAllByRole('img')).toHaveLength(1);
    expect(within(viewer()).getByRole('button', { name: 'Close' })).toHaveFocus();
    expect(await axeResults(container.ownerDocument.body)).toHaveNoViolations();
  });

  it('downloads only the memory shown and its neighbours, which wait beside it', async () => {
    const received: string[] = [];
    server.use(proxyAnswers(received), onePage(...firstFive()));
    await openHidden();
    received.length = 0;
    await openViewer(tileName(3));

    expect(fromMemory(await arrives())).toBe(proxyUrl(id(3), 'preview'));
    await waitFor(() => {
      expect(neighbours()).toEqual([
        keptSource(proxyUrl(id(2), 'preview')),
        keptSource(proxyUrl(id(4), 'preview')),
      ]);
    });
    expect(track().querySelectorAll('[role="img"]')).toHaveLength(3);
    expect(received.filter((url) => url.includes('/preview?')).sort()).toEqual(
      [2, 3, 4].map((n) => proxyUrl(id(n), 'preview')),
    );
  });

  it('downloads the next neighbour as it moves', async () => {
    server.use(onePage(...firstFive()));
    await openHidden();
    await openViewer(tileName(3));

    await user().keyboard('{ArrowRight}');

    await waitFor(() => {
      expect(neighbours()).toEqual([
        keptSource(proxyUrl(id(3), 'preview')),
        keptSource(proxyUrl(id(5), 'preview')),
      ]);
    });
  });

  it('lets go of a download once closed', async () => {
    const aborted: string[] = [];
    const received: string[] = [];
    const stalled = proxyUrl(id(2), 'preview');
    server.use(
      stalledProxy(stalled, aborted, received),
      onePage(...[1, 2, 3].map((n) => hidden(n, at(11, 18, 10 - n)))),
    );
    await openHidden();
    await openViewer(tileName(3));
    await waitFor(() => {
      expect(received).toContain(stalled);
    });

    await user().keyboard('{Escape}');
    await advance(0);

    expect(aborted).toEqual([stalled]);
  });

  it('stops listening to the keys once closed', async () => {
    const received: string[] = [];
    server.use(proxyAnswers(received), onePage(...firstFive()));
    await openHidden();
    await openViewer(tileName(1));
    await user().keyboard('{Escape}');
    await advance(0);
    received.length = 0;

    await user().keyboard('{ArrowRight}{ArrowRight}');
    await advance(0);

    expect(received).toEqual([]);
  });

  it('shows a memory with no preview yet without its BlurHash', async () => {
    paintsBlurhashes();
    server.use(
      onePage(
        hidden(1, at(11, 18), {
          blurhash: 'LEHV6nWB2yk8pyo0adR*.7kCMdnj',
          proxies: { thumbnail: null, preview: null, video: null },
        }),
      ),
    );
    await openHidden();
    await openViewer(tileName(1));

    expect(shown().querySelector('canvas')).toBeNull();
    expect(shownImage()).toBeNull();
  });

  it.each([
    [at(11, 18, 0), 'today'],
    [at(11, 17, 23), 'yesterday'],
    [at(10, 20, 9), '29 days ago'],
    [at(10, 19, 9), 'last month'],
    [at(9, 1, 9), '2 months ago'],
    [at(12, 1, 9, 2025), '11 months ago'],
    [at(11, 19, 9, 2025), 'last year'],
    [at(11, 1, 9, 2025), 'last year'],
    [at(1, 1, 9, 2023), '3 years ago'],
  ])('says when it was hidden, %s as %s', async (when, ago) => {
    server.use(onePage(hidden(12, when)));
    await openHidden();

    await openViewer(tileName(12));

    expect(caption()).toHaveTextContent(`Hidden ${ago}`);
  });

  it('moves with the arrow keys, shifted or not, and its edges, stopping at either end and never by itself', async () => {
    server.use(onePage(hidden(1, at(11, 18)), hidden(2, at(11, 17)), hidden(3, at(11, 16))));
    await openHidden();
    await openViewer(tileName(2));

    await user().keyboard('{ArrowRight}');
    expect(caption()).toHaveTextContent('Taken Nov 3, 2019');
    await user().keyboard('{ArrowRight}');
    expect(caption()).toHaveTextContent('Taken Nov 3, 2019');
    await user().click(zone('Previous'));
    await user().click(zone('Previous'));
    await user().click(zone('Previous'));
    expect(caption()).toHaveTextContent('Taken Nov 1, 2019');
    await user().click(zone('Next'));
    expect(caption()).toHaveTextContent('Taken Nov 2, 2019');
    await user().keyboard('{Shift>}{ArrowRight}{/Shift}');
    expect(caption()).toHaveTextContent('Taken Nov 3, 2019');
    await user().keyboard('{Shift>}{ArrowLeft}{/Shift}');
    expect(caption()).toHaveTextContent('Taken Nov 2, 2019');
    await user().click(middle());
    await user().keyboard(' ');
    await advance(60_000);
    expect(caption()).toHaveTextContent('Taken Nov 2, 2019');
  });

  it('follows a sideways swipe to the next memory, and springs back at the end', async () => {
    server.use(onePage(hidden(1, at(11, 18)), hidden(2, at(11, 17))));
    await openHidden();
    await openViewer(tileName(1));

    const release = await drag(-200, 0, middle());
    expect(track().style.transform).toBe('translateX(-200px)');
    const bar = document.querySelector('[data-floating]') as HTMLElement;
    expect(bar.style.getPropertyValue('--bar-opacity')).toBe('1');
    await release();
    expect(caption()).toHaveTextContent('Taken Nov 2, 2019');

    await swipe(-300, 0, middle());
    expect(caption()).toHaveTextContent('Taken Nov 2, 2019');
    expect(track().style.transform).toBe('none');
  });

  it('shrinks with its controls as it is pulled down, and closes past a third of the screen', async () => {
    server.use(onePage(hidden(1, at(11, 18))));
    await openHidden();
    await openViewer(tileName(1));

    const release = await drag(0, 384, middle());
    expect(card().style.transform).toBe('translateY(384px) scale(0.8)');
    expect(card()).toContainElement(within(viewer()).getByRole('button', { name: 'Unhide' }));
    expect(card()).toContainElement(within(viewer()).getByRole('button', { name: 'Close' }));
    await release();

    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('ignores a second finger while the first drags', async () => {
    server.use(onePage(hidden(1, at(11, 18)), hidden(2, at(11, 17))));
    await openHidden();
    await openViewer(tileName(1));
    const release = await drag(0, 50, middle());

    await secondFinger({ clientX: 700, clientY: 300 }).tap(zone('Next'));
    await release();

    expect(caption()).toHaveTextContent('Taken Nov 1, 2019');
    await user().click(zone('Next'));
    expect(caption()).toHaveTextContent('Taken Nov 2, 2019');
  });

  it("does not end the first finger's hold with a second one after more memories load", async () => {
    const next = hold();
    server.use(laterPagesAfter(next.until, [hidden(1, at(11, 18))], [hidden(2, at(11, 17))]));
    await openHidden();
    await openViewer(tileName(1));
    const first = { pointerId: 1, isPrimary: true, button: 0, pointerType: 'touch' };
    const unhide = () => within(viewer()).queryByRole('button', { name: 'Unhide' });
    fireEvent.pointerDown(middle(), first);
    await advance(600);
    next.release();
    await waitFor(() => {
      expect(neighbours()).toHaveLength(1);
    });

    await secondFinger({ clientX: 700, clientY: 300 }).tap(zone('Next'));
    expect(unhide()).toBeNull();

    fireEvent.pointerUp(middle(), first);
    await advance(0);
    expect(unhide()).toBeVisible();
  });

  it('hides its controls while held', async () => {
    server.use(onePage(hidden(1, at(11, 18))));
    await openHidden();
    await openViewer(tileName(1));
    const pointer = user();

    await pointer.pointer({ keys: '[MouseLeft>]', target: zone('Next') });
    await advance(1000);
    expect(within(viewer()).queryByRole('button', { name: 'Unhide' })).toBeNull();

    await pointer.pointer({ keys: '[/MouseLeft]', target: zone('Next') });
    expect(within(viewer()).getByRole('button', { name: 'Unhide' })).toBeVisible();
    expect(caption()).toHaveTextContent('Taken Nov 1, 2019');
  });

  it('closes on Esc and on its close button, back to the grid', async () => {
    server.use(onePage(hidden(1, at(11, 18)), hidden(2, at(11, 17))));
    await openHidden();
    act(() => {
      tile(tileName(2)).focus();
    });
    await user().keyboard('{Enter}');
    expect(caption()).toHaveTextContent('Taken Nov 2, 2019');

    await user().keyboard('{Escape}');
    await advance(100);
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(tile(tileName(2))).toHaveFocus();

    await openViewer(tileName(1));
    await user().click(within(viewer()).getByRole('button', { name: 'Close' }));
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('offers only Unhide, no star or like', async () => {
    server.use(onePage(hidden(1, at(11, 18))));
    await openHidden();
    await openViewer(tileName(1));

    expect(within(viewer()).getByRole('button', { name: 'Unhide' })).toBeVisible();
    expect(within(viewer()).queryByRole('button', { name: 'Star' })).toBeNull();
    expect(within(viewer()).queryByRole('button', { name: 'Like' })).toBeNull();
  });

  it('fetches the next page as it nears the end of what is loaded', async () => {
    server.use(pages(firstFive(), [hidden(6, at(11, 17))]));
    await openHidden();
    await openViewer(tileName(1));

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
    expect(caption()).toHaveTextContent('Taken Nov 6, 2019');
  });

  it('fetches the next page when it opens near the end of what is loaded, and again while what arrives is short', async () => {
    server.use(pages(firstFive(), [hidden(6, at(11, 17))], [hidden(7, at(11, 16))]));
    await openHidden();
    await openViewer(tileName(5));

    await waitFor(() => {
      expect(allTiles()).toHaveLength(7);
    });
    expect(asked).toEqual([null, 'page1', 'page2']);
  });

  it('fetches on past a page that arrives empty while it is at the end', async () => {
    server.use(pages(firstFive(), [], [hidden(6, at(11, 17))]));
    await openHidden();
    await openViewer(tileName(5));

    await waitFor(() => {
      expect(allTiles()).toHaveLength(6);
    });
    expect(asked).toEqual([null, 'page1', 'page2']);
  });

  it('fetches the next page when an unhide brings it near the end of what is loaded', async () => {
    server.use(pages(firstFive(), [hidden(6, at(11, 17))]));
    await openHidden();
    await openViewer(tileName(2));
    await advance(0);
    expect(asked).toEqual([null]);

    await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));

    await waitFor(() => {
      expect(asked).toEqual([null, 'page1']);
    });
  });

  it('asks for nothing more once closed, even when a page it asked for arrives', async () => {
    const next = hold();
    server.use(
      laterPagesAfter(next.until, firstFive(), [hidden(6, at(11, 17))], [hidden(7, at(11, 16))]),
    );
    await openHidden();
    await openViewer(tileName(5));
    await advance(0);
    expect(asked).toEqual([null, 'page1']);

    await user().keyboard('{Escape}');
    next.release();
    expect(await screen.findByRole('button', { name: tileName(6) })).toBeVisible();
    await advance(0);

    expect(asked).toEqual([null, 'page1']);
  });

  it('shows the compact preview on a phone that decodes JPEG XL', async () => {
    const { proxies } = memory(id(1), 2019);
    server.use(
      onePage(
        hidden(1, at(11, 18), {
          proxies: { ...proxies, compactPreview: proxyPath(id(1), 'compact-preview') },
        }),
      ),
    );
    renderApp('/hidden', { display: fakeDisplay({ jpegXl: true, longEdge: 844 }) });
    await screen.findAllByRole('button', { name: /, taken / });
    await openViewer(tileName(1));

    expect(fromMemory(await arrives())).toBe(proxyUrl(id(1), 'compact-preview'));
  });

  it('shows a photo at full preview size and its BlurHash until it decodes', async () => {
    paintsBlurhashes();
    server.use(onePage(hidden(1, at(11, 18), { blurhash: 'LEHV6nWB2yk8pyo0adR*.7kCMdnj' })));
    await openHidden();
    await openViewer(tileName(1));

    const image = await arrives();
    expect(fromMemory(image)).toBe(proxyUrl(id(1), 'preview'));
    expect(shown().querySelector('canvas')).not.toBeNull();
    fireEvent.load(image);
    await advance(0);
    expect(shown().querySelector('canvas')).toBeNull();
  });

  it('says a photo that cannot load could not be loaded', async () => {
    server.use(onePage(hidden(1, at(11, 18))));
    await openHidden();
    await openViewer(tileName(1));
    expect(within(viewer()).queryByText("Couldn't load this memory")).toBeNull();

    fireEvent.error(await arrives());

    expect(await within(viewer()).findByText("Couldn't load this memory")).toBeVisible();
  });
});

describe('a video and a Live Photo in the viewer', () => {
  const videoMemory = (n: number, when: Date) =>
    hidden(n, when, {
      mediaType: 'Video',
      durationSeconds: 12,
      proxies: {
        thumbnail: `proxies/${id(n)}/thumbnail?v=0123456789abcdef`,
        preview: `proxies/${id(n)}/preview?v=0123456789abcdef`,
        video: `proxies/${id(n)}/video?v=0123456789abcdef`,
      },
    });
  const liveMemory = (n: number, when: Date) =>
    hidden(n, when, {
      mediaType: 'LivePhoto',
      livePhotoVideoUrl: `proxies/mov${String(n)}/video?v=1`,
    });
  const video = () => viewer().querySelector('video:not([preload])') as HTMLVideoElement;
  const circle = () => viewer().querySelector('[data-circle]');
  const liveButton = () => within(viewer()).queryByRole('button', { name: 'Play Live Photo' });

  it('plays a video muted, with sound on request, over its poster', async () => {
    server.use(onePage(videoMemory(1, at(11, 18))));
    await openHidden();
    await openViewer(tileName(1, 'Video'));

    expect(video()).toHaveAttribute('src', proxyUrl(id(1), 'video'));
    expect(video()).toBeVisible();
    await waitFor(() => {
      expect(video()).toHaveAttribute('poster', keptSource(proxyUrl(id(1), 'preview')));
    });
    expect(video().muted).toBe(true);
    await user().click(within(viewer()).getByRole('button', { name: 'Turn sound on' }));
    expect(video().muted).toBe(false);
    await user().click(within(viewer()).getByRole('button', { name: 'Turn sound off' }));
    expect(video().muted).toBe(true);
  });

  it('turns the sound on and off from the M key, and says so on its button', async () => {
    server.use(onePage(videoMemory(1, at(11, 18))));
    await openHidden();
    await openViewer(tileName(1, 'Video'));
    await within(viewer()).findByRole('button', { name: 'Turn sound on' });

    fireEvent.keyDown(document, { key: 'm' });
    await advance(0);

    expect(within(viewer()).getByRole('button', { name: 'Turn sound off' })).toBeVisible();
    expect(video().muted).toBe(false);

    fireEvent.keyDown(document, { key: 'm' });
    await advance(0);

    expect(within(viewer()).getByRole('button', { name: 'Turn sound on' })).toBeVisible();
  });

  it('moves its one video to the memory shown, never playing the one beside it', async () => {
    server.use(onePage(videoMemory(1, at(11, 18)), videoMemory(2, at(11, 17))));
    await openHidden();
    await openViewer(tileName(1, 'Video'));
    const first = video();

    await user().keyboard('{ArrowRight}');

    expect(video()).toBe(first);
    expect(video()).toHaveAttribute('src', proxyUrl(id(2), 'video'));
    expect(viewer().querySelectorAll('video:not([preload])')).toHaveLength(1);
  });

  it('pauses and plays on from a tap in its middle, Space and its Pause button, keeping focus on Close', async () => {
    const pause = vi.spyOn(HTMLMediaElement.prototype, 'pause');
    server.use(onePage(videoMemory(1, at(11, 18))));
    await openHidden();
    await openViewer(tileName(1, 'Video'));
    fireEvent.playing(video());
    await advance(16);
    expect(within(viewer()).getByRole('button', { name: 'Close' })).toHaveFocus();

    await user().click(middle());
    expect(circle()).toHaveAttribute('data-circle', 'paused');
    expect(pause).toHaveBeenCalled();
    await user().keyboard(' ');
    expect(circle()).toHaveAttribute('data-circle', 'resumed');
    await advance(1000);
    expect(circle()).toBeNull();
    await user().click(within(viewer()).getByRole('button', { name: 'Pause' }));
    expect(within(viewer()).getByRole('button', { name: 'Play' })).toBeVisible();
    expect(circle()).toHaveAttribute('data-circle', 'paused');
  });

  it('shows a turning circle until it plays', async () => {
    server.use(onePage(videoMemory(1, at(11, 18))));
    await openHidden();
    await openViewer(tileName(1, 'Video'));

    expect(circle()).toHaveAttribute('data-circle', 'loading');
    fireEvent.playing(video());
    await advance(1000);
    expect(circle()).toBeNull();
  });

  it('rests on its end, and plays again from a tap in its middle', async () => {
    server.use(onePage(videoMemory(1, at(11, 18))));
    await openHidden();
    await openViewer(tileName(1, 'Video'));
    fireEvent.playing(video());
    fireEvent.ended(video());
    await advance(0);
    const src = vi.spyOn(HTMLMediaElement.prototype, 'src', 'set');

    await user().click(middle());

    expect(src).toHaveBeenCalledWith(proxyUrl(id(1), 'video'));
  });

  it('shows the poster when a video cannot play', async () => {
    server.use(onePage(videoMemory(1, at(11, 18))));
    await openHidden();
    await openViewer(tileName(1, 'Video'));

    fireEvent.error(video());
    await advance(0);
    fireEvent.error(video());
    await advance(0);

    expect(video()).not.toBeVisible();
    expect(fromMemory(await arrives('Video'))).toBe(proxyUrl(id(1), 'preview'));
  });

  it('shows a Live Photo still, playing it only from its Live button, never on a tap or hold', async () => {
    server.use(onePage(liveMemory(1, at(11, 18)), hidden(2, at(11, 17))));
    await openHidden();
    await openViewer(tileName(1, 'Live Photo'));
    fireEvent.load(await arrives('Live Photo'));
    await advance(0);
    expect(video()).not.toBeVisible();

    await user().click(middle());
    const pointer = user();
    await pointer.pointer({ keys: '[MouseLeft>]', target: zone('Next') });
    await advance(1000);
    await pointer.pointer({ keys: '[/MouseLeft]', target: zone('Next') });
    expect(video()).not.toBeVisible();
    expect(video()).not.toHaveAttribute('src');

    await user().click(liveButton() as HTMLElement);
    await waitFor(() => {
      expect(video()).toHaveAttribute('src', keptSource('/api/v1/proxies/mov1/video?v=1'));
    });
    fireEvent.playing(video());
    await advance(0);
    expect(video()).toBeVisible();
    expect(video().muted).toBe(true);
    expect(within(viewer()).queryByRole('button', { name: 'Turn sound on' })).toBeNull();
    fireEvent.ended(video());
    await advance(0);
    expect(video()).not.toBeVisible();

    await user().click(liveButton() as HTMLElement);
    fireEvent.playing(video());
    await advance(0);
    expect(video()).toBeVisible();
  });

  it('plays a Live Photo to its end, through a hold and another press of Live', async () => {
    server.use(onePage(liveMemory(1, at(11, 18))));
    await openHidden();
    await openViewer(tileName(1, 'Live Photo'));
    fireEvent.load(await arrives('Live Photo'));
    await advance(0);
    await user().click(liveButton() as HTMLElement);
    await waitFor(() => {
      expect(video()).toHaveAttribute('src', keptSource('/api/v1/proxies/mov1/video?v=1'));
    });
    fireEvent.playing(video());
    await advance(0);
    const src = vi.spyOn(HTMLMediaElement.prototype, 'src', 'set');
    const pause = vi.spyOn(HTMLMediaElement.prototype, 'pause');

    const pointer = user();
    await pointer.pointer({ keys: '[MouseLeft>]', target: middle() });
    await advance(1000);
    expect(liveButton()).toHaveAttribute('data-live', 'playing');
    await pointer.pointer({ keys: '[/MouseLeft]', target: middle() });
    await user().click(liveButton() as HTMLElement);

    expect(video()).toBeVisible();
    expect(src).not.toHaveBeenCalled();
    expect(pause).not.toHaveBeenCalled();
    fireEvent.ended(video());
    await advance(0);
    await user().click(liveButton() as HTMLElement);
    expect(src).toHaveBeenCalledOnce();
  });

  it('shows a Live Photo still again each time it appears', async () => {
    server.use(onePage(liveMemory(1, at(11, 18)), hidden(2, at(11, 17))));
    await openHidden();
    await openViewer(tileName(1, 'Live Photo'));
    fireEvent.load(await arrives('Live Photo'));
    await advance(0);
    await user().click(liveButton() as HTMLElement);

    await user().keyboard('{ArrowRight}{ArrowLeft}');

    expect(video()).not.toBeVisible();
    expect(liveButton()).toHaveAttribute('data-live', 'still');
  });
});

describe('an undated memory', () => {
  const undated = (n: number, when: Date) => hidden(n, when, {}, null);
  const withUndated = () => [hidden(1, at(11, 17)), undated(2, at(11, 16)), hidden(3, at(11, 14))];

  it('is listed among the others by when it was hidden, named undated', async () => {
    server.use(onePage(...withUndated()));
    const { container } = await openHidden();

    expect(tilesIn('This week')).toEqual([tileName(1), 'Photo, undated']);
    expect(tilesIn('This month')).toEqual([tileName(3)]);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('is captioned undated in the viewer, with when it was hidden', async () => {
    server.use(onePage(...withUndated()));
    await openHidden();

    await openViewer('Photo, undated');

    expect(within(viewer()).getByText(/^Undated /)).toHaveTextContent(
      'Undated · Hidden 2 days ago',
    );
  });

  it('is unhidden like any other', async () => {
    server.use(onePage(...withUndated()));
    await openHidden();
    await openViewer('Photo, undated');

    await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));

    expect(caption()).toHaveTextContent('Taken Nov 3, 2019');
    await waitFor(() => {
      expect(screen.queryByRole('button', { name: 'Photo, undated', hidden: true })).toBeNull();
    });
    await waitFor(() => {
      expect(sent).toEqual([{ id: id(2), body: { hidden: false } }]);
    });
  });

  it('is back in Undated once unhidden', async () => {
    const modified = new Date(2022, 9, 20, 12);
    server.use(
      onePage(...withUndated()),
      undatedAnswers(() => ({
        items: sent.length > 0 ? [undatedMemory(id(2), modified)] : [],
        next: null,
      })),
    );
    const { router } = await openHidden();
    await openViewer('Photo, undated');
    await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));
    await waitFor(() => {
      expect(sent).toHaveLength(1);
    });

    await act(() => router.navigate({ to: '/undated' }));

    expect(
      await screen.findByRole('button', { name: 'Photo, modified Oct 20, 2022' }),
    ).toBeVisible();
  });
});

describe('unhiding', () => {
  const three = () => [hidden(1, at(11, 18)), hidden(2, at(11, 17)), hidden(3, at(11, 16))];

  it.each(motions)(
    'takes the memory out at once, moves to the next, and offers Undo, under %s',
    async (_, motion) => {
      motion();
      server.use(onePage(...three()));
      const { container } = await openHidden();
      await openViewer(tileName(2));

      await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));

      expect(caption()).toHaveTextContent('Taken Nov 3, 2019');
      await waitFor(() => {
        expect(allTiles()).toEqual([tileName(1), tileName(3)]);
      });
      expect(await screen.findByText('Memory unhidden')).toBeVisible();
      await waitFor(() => {
        expect(sent).toEqual([{ id: id(2), body: { hidden: false } }]);
      });
      expect(await axeResults(container.ownerDocument.body)).toHaveNoViolations();
    },
  );

  it('puts the memory back in its place on Undo, hiding it again', async () => {
    server.use(onePage(...three()));
    await openHidden();
    await openViewer(tileName(2));
    await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));
    await user().keyboard('{Escape}');

    await user().click(await screen.findByRole('button', { name: 'Undo' }));

    expect(allTiles()).toEqual([tileName(1), tileName(2), tileName(3)]);
    await waitFor(() => {
      expect(sent).toEqual([
        { id: id(2), body: { hidden: false } },
        { id: id(2), body: { hidden: true } },
      ]);
    });
  });

  it('offers Undo for the last of two unhidden memories only', async () => {
    server.use(onePage(...three()));
    await openHidden();
    await openViewer(tileName(1));
    await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));
    await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));
    await user().keyboard('{Escape}');
    await toastsLeft();

    await user().click(screen.getByRole('button', { name: 'Undo' }));

    expect(allTiles()).toEqual([tileName(2), tileName(3)]);
    await waitFor(() => {
      expect(sent).toEqual([
        { id: id(1), body: { hidden: false } },
        { id: id(2), body: { hidden: false } },
        { id: id(2), body: { hidden: true } },
      ]);
    });
  });

  it('moves to the one before when the last memory is unhidden', async () => {
    server.use(onePage(...three()));
    await openHidden();
    await openViewer(tileName(3));

    await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));

    expect(caption()).toHaveTextContent('Taken Nov 2, 2019');
  });

  it('closes the viewer when the only memory left is unhidden', async () => {
    server.use(onePage(hidden(1, at(11, 18))));
    await openHidden();
    await openViewer(tileName(1));

    await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(screen.getByText('Nothing here yet.')).toBeVisible();
    await user().click(await screen.findByRole('button', { name: 'Undo' }));
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(allTiles()).toEqual([tileName(1)]);
    await waitFor(() => {
      expect(sent).toEqual([
        { id: id(1), body: { hidden: false } },
        { id: id(1), body: { hidden: true } },
      ]);
    });
  });

  it("puts the memory back with Couldn't save when the unhide fails", async () => {
    server.use(
      onePage(...three()),
      interactionAnswers(sent, () => HttpResponse.json({ status: 500 }, { status: 500 })),
    );
    await openHidden();
    await openViewer(tileName(2));

    await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));

    expect(await screen.findByText("Couldn't save")).toBeVisible();
    expect(allTiles()).toEqual([tileName(1), tileName(2), tileName(3)]);
    await toastsLeft();
    expect(screen.queryByText('Memory unhidden')).toBeNull();
  });

  it("keeps the memory out with Couldn't save when Undo fails", async () => {
    let fails = false;
    server.use(
      onePage(...three()),
      interactionAnswers(sent, () =>
        fails ? HttpResponse.json({ status: 500 }, { status: 500 }) : undefined,
      ),
    );
    await openHidden();
    await openViewer(tileName(2));
    await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));
    await waitFor(() => {
      expect(sent).toHaveLength(1);
    });
    fails = true;

    await user().click(await screen.findByRole('button', { name: 'Undo' }));

    expect(await screen.findByText("Couldn't save")).toBeVisible();
    await waitFor(() => {
      expect(allTiles()).toEqual([tileName(1), tileName(3)]);
    });
  });

  it('marks the days and bursts stale once an unhide or its Undo is saved, so stories reload', async () => {
    const today = '2026-11-18';
    server.use(pages(three()));
    const { router } = renderApp('/hidden');
    await screen.findAllByRole('button', { name: /, taken / });
    const { queryClient } = router.options.context;
    queryClient.setQueryData(['on-this-day', today], { years: [] });
    queryClient.setQueryData(['burst', 'b1'], []);
    const stale = () =>
      [
        ['on-this-day', today],
        ['burst', 'b1'],
      ].map((key) => queryClient.getQueryState(key)?.isInvalidated);
    expect(stale()).toEqual([false, false]);
    await openViewer(tileName(2));

    await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));

    await waitFor(() => {
      expect(stale()).toEqual([true, true]);
    });
    await advance(1000);
    expect(asked).toEqual([null]);
    expect(allTiles()).toEqual([tileName(1), tileName(3)]);
  });

  it('leaves the days alone when the unhide is not saved', async () => {
    server.use(
      onePage(...three()),
      interactionAnswers(sent, () => HttpResponse.json({ status: 500 }, { status: 500 })),
    );
    const { router } = renderApp('/hidden');
    await screen.findAllByRole('button', { name: /, taken / });
    const { queryClient } = router.options.context;
    queryClient.setQueryData(['on-this-day', '2026-11-18'], { years: [] });
    await openViewer(tileName(2));

    await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));

    expect(await screen.findByText("Couldn't save")).toBeVisible();
    expect(queryClient.getQueryState(['on-this-day', '2026-11-18'])?.isInvalidated).toBe(false);
  });

  it('lists a memory hidden again on top when the screen opens again', async () => {
    let order = three();
    server.use(hiddenAnswers(() => ({ items: order, next: null })));
    const { router } = await openHidden();
    await openViewer(tileName(2));
    await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));
    await user().keyboard('{Escape}');
    await user().click(await screen.findByRole('button', { name: 'Undo' }));
    expect(allTiles()).toEqual([tileName(1), tileName(2), tileName(3)]);

    order = [hidden(2, at(11, 18, 9)), hidden(1, at(11, 18)), hidden(3, at(11, 16))];
    const { queryClient } = router.options.context;
    queryClient.setQueryData(['on-this-day', '2026-11-18'], { years: [] });
    await act(() => router.navigate({ to: '/settings' }));
    expect(queryClient.getQueryData(['on-this-day', '2026-11-18'])).toEqual({ years: [] });
    await act(() => router.navigate({ to: '/hidden' }));

    await waitFor(() => {
      expect(allTiles()).toEqual([tileName(2), tileName(1), tileName(3)]);
    });
  });
});

// ============================================================================
// Unhiding several (#574)
// ============================================================================

const box = (day: number) => screen.getByRole('checkbox', { name: tileName(day) });
const selectionBar = () => screen.queryByRole('button', { name: /^Unhide \d+$/ });
const confirmation = () => screen.getByRole('dialog', { name: /^Unhide \d+ memor/ });
const toast = (text: string) => screen.findByText(text);
const fails = () => HttpResponse.json({ status: 500 }, { status: 500 });

async function unhideSelected() {
  await user().click(selectionBar() as HTMLElement);
  await user().click(within(confirmation()).getByRole('button', { name: 'Unhide' }));
}

const sixOverTwoHeadings = () => [
  ...[1, 2, 3].map((n) => hidden(n, at(11, 18, 10 - n))),
  ...[4, 5, 6].map((n) => hidden(n, at(11, 17, 10 - n))),
];

function many(count: number) {
  return Array.from({ length: count }, (_, index) =>
    hiddenMemory(id(index + 1), at(11, 18, 9), {}, takenOn(12)),
  );
}

const rowSpace = () => selectRow().parentElement as HTMLElement;

describe('selecting hidden memories', () => {
  it('pins its row to the screen while it sticks and a selection is on', async () => {
    server.use(onePage(...firstFive()));
    await openHidden();
    await startSelecting();
    expect(selectRow()).not.toHaveAttribute('data-stuck');
    rowSpace().style.top = '59px';
    const place = vi.spyOn(rowSpace(), 'getBoundingClientRect');
    const scrolledTo = (top: number) => {
      place.mockReturnValue(new DOMRect(0, top, 300, 44));
      fireEvent.scroll(window);
    };

    scrolledTo(60);
    expect(selectRow()).not.toHaveAttribute('data-stuck');
    scrolledTo(59.5);
    expect(selectRow()).toHaveAttribute('data-stuck', 'true');
    scrolledTo(120);
    expect(selectRow()).not.toHaveAttribute('data-stuck');

    scrolledTo(59);
    await user().click(within(selectRow()).getByRole('button', { name: 'Cancel' }));
    expect(selectRow()).not.toHaveAttribute('data-stuck');
  });

  it('turns on from Select in the row above the list, where Select all joins and Cancel takes its place, with no top bar', async () => {
    server.use(onePage(...firstFive()));
    const { container } = await openHidden();

    await startSelecting();

    expect(
      within(selectRow())
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['Select all', 'Cancel']);
    expect(screen.queryByRole('banner')).toBeNull();
    expect(box(1)).not.toBeChecked();
    expect(box(1)).toHaveAttribute('data-selecting', 'true');
    expect(selectionBar()).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();

    await user().click(within(selectRow()).getByRole('button', { name: 'Cancel' }));
    expect(
      within(selectRow())
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['Select']);
    expect(
      within(screen.getByRole('navigation')).getByRole('button', { name: 'Back' }),
    ).toBeVisible();
    expect(screen.queryByRole('checkbox')).toBeNull();
    expect(tile(tileName(1))).toBeVisible();
  });

  it('lays its row over the first heading, and over nothing once the list it emptied has none', async () => {
    const answer = hold();
    server.use(
      hiddenAnswers((after) =>
        after === null ? { items: [hidden(1, at(11, 18))], next: 'page1' } : fails(),
      ),
      setHiddenAnswers([], async ({ ids }) => {
        await answer.until;
        return ids;
      }),
    );
    intoView();
    await openHidden();
    await advance(10_000);
    await startSelecting();
    expect(rowSpace().className).toContain(' -mb-[');

    await user().click(box(1));
    await unhideSelected();

    expect(screen.getByText("Couldn't load more hidden memories.")).toBeVisible();
    expect(rowSpace().className).not.toContain('-mb-[');
    answer.release();
    expect(await toast('1 memory unhidden')).toBeVisible();
  });

  it('offers no Select while nothing is hidden', async () => {
    server.use(onePage());
    renderApp('/hidden');
    expect(await screen.findByText('Nothing here yet.')).toBeVisible();

    expect(screen.queryByRole('button', { name: 'Select' })).toBeNull();
  });

  it('toggles a tile on tap instead of opening it, with Unhide and the count at the bottom, announced', async () => {
    server.use(onePage(...firstFive()));
    const { container } = await openHidden();
    await startSelecting();

    await user().click(box(1));
    await user().click(box(3));
    expect(checkedTiles()).toEqual([tileName(1), tileName(3)]);
    expect(selectionBar()).toHaveTextContent('Unhide 2');
    expect(screen.getByText('2 memories selected')).toHaveAttribute('aria-live', 'polite');

    await user().click(box(3));
    expect(checkedTiles()).toEqual([tileName(1)]);
    expect(screen.getByText('1 memory selected')).toBeVisible();
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('toggles the focused tile with Space and Enter', async () => {
    server.use(onePage(...firstFive()));
    await openHidden();
    await startSelecting();
    act(() => {
      box(2).focus();
    });

    await user().keyboard(' ');
    expect(checkedTiles()).toEqual([tileName(2)]);
    await user().keyboard('{Enter}');
    expect(checkedTiles()).toEqual([]);
  });

  it('selects a range across headings with Shift, in reading order', async () => {
    server.use(onePage(...sixOverTwoHeadings()));
    await openHidden();
    await startSelecting();

    const typing = user();
    await typing.click(box(2));
    await typing.keyboard('{Shift>}');
    await typing.click(box(5));
    await typing.keyboard('{/Shift}');

    expect(checkedTiles()).toEqual([2, 3, 4, 5].map((day) => tileName(day)));
  });

  it('selects every tile with Select all or Ctrl+A, then offers Deselect all', async () => {
    server.use(onePage(...firstFive()));
    await openHidden();
    await startSelecting();

    fireEvent.keyDown(box(1), { key: 'a', ctrlKey: true });
    expect(checkedTiles()).toHaveLength(5);
    await user().click(within(selectRow()).getByRole('button', { name: 'Deselect all' }));
    expect(checkedTiles()).toEqual([]);
    await user().click(within(selectRow()).getByRole('button', { name: 'Select all' }));
    expect(checkedTiles()).toHaveLength(5);
  });

  it('asks before Select all loads the rest, with the total, then selects them all', async () => {
    server.use(pages([hidden(1, at(11, 18)), hidden(2, at(11, 18))], [hidden(3, at(11, 17))]));
    await openHidden();
    await startSelecting();

    await user().click(within(selectRow()).getByRole('button', { name: 'Select all' }));
    const dialog = screen.getByRole('dialog', { name: 'Select all 3?' });
    expect(dialog).toHaveTextContent('1 more needs to load first.');
    await user().click(within(dialog).getByRole('button', { name: 'Load and select' }));

    await waitFor(() => {
      expect(checkedTiles()).toEqual([1, 2, 3].map((day) => tileName(day)));
    });
    expect(selectionBar()).toHaveTextContent('Unhide 3');
  });

  it('keeps its numbers while it closes, as the rest loads', async () => {
    server.use(pages([hidden(1, at(11, 18)), hidden(2, at(11, 18))], [hidden(3, at(11, 17))]));
    const exits = holdExits();
    await openHidden();
    await startSelecting();
    await user().click(within(selectRow()).getByRole('button', { name: 'Select all' }));

    await user().click(
      within(screen.getByRole('dialog')).getByRole('button', { name: 'Load and select' }),
    );
    await waitFor(() => {
      expect(checkedTiles()).toEqual([1, 2, 3].map((day) => tileName(day)));
    });

    const dialog = screen.getByRole('dialog', { name: 'Select all 3?' });
    expect(dialog).toHaveTextContent('1 more needs to load first.');
    exits.finish();
    await advance(0);
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it.each(motions)('is gone once Select all is cancelled under %s', async (_, motion) => {
    motion();
    server.use(pages([hidden(1, at(11, 18)), hidden(2, at(11, 18))], [hidden(3, at(11, 17))]));
    const { container } = await openHidden();
    await startSelecting();
    await user().click(within(selectRow()).getByRole('button', { name: 'Select all' }));

    await user().click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel' }));

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(checkedTiles()).toEqual([]);
    expect(await axeResults(container.ownerDocument.body)).toHaveNoViolations();
  });

  it('counts in Select all only what is still hidden after an unhide', async () => {
    server.use(
      pages(
        [1, 2, 3].map((n) => hidden(n, at(11, 18, 10 - n))),
        [hidden(4, at(11, 17))],
      ),
      setHiddenAnswers([]),
    );
    await openHidden();
    await startSelecting();
    await user().click(box(1));
    await unhideSelected();
    expect(await toast('1 memory unhidden')).toBeVisible();
    await startSelecting();

    await user().click(within(selectRow()).getByRole('button', { name: 'Select all' }));

    const dialog = screen.getByRole('dialog', { name: 'Select all 3?' });
    expect(dialog).toHaveTextContent('1 more needs to load first.');
  });

  it('ends once the screen is left', async () => {
    server.use(onePage(...firstFive()));
    const { router } = await openHidden();
    await startSelecting();
    await user().click(box(1));

    await act(() => router.navigate({ to: '/settings' }));
    await act(() => router.navigate({ to: '/hidden' }));

    expect(await screen.findByRole('button', { name: tileName(1) })).toBeVisible();
    expect(screen.queryByRole('checkbox')).toBeNull();
    expect(within(selectRow()).getByRole('button', { name: 'Select' })).toBeVisible();
  });
});

describe('painting a run of tiles', () => {
  const onPlace = tileGrid(3, 100);
  const onTile = (day: number, pointerType = 'mouse') => onPlace(day - 1, pointerType);

  async function selectingSix() {
    server.use(onePage(...sixOverTwoHeadings()));
    await openHidden();
    await startSelecting();
  }

  it('selects in reading order every tile from where a mouse drag starts to where it is, across headings', async () => {
    await selectingSix();

    fireEvent.pointerDown(box(2), onTile(2));
    fireEvent.pointerMove(document.body, onTile(3));
    fireEvent.pointerMove(document.body, onTile(5));
    fireEvent.pointerUp(document.body, onTile(5));

    expect(checkedTiles()).toEqual([2, 3, 4, 5].map((day) => tileName(day)));
    expect(screen.getByText('4 memories selected')).toBeVisible();
  });

  it('deselects the run when the drag starts on a selected tile', async () => {
    await selectingSix();
    await user().click(within(selectRow()).getByRole('button', { name: 'Select all' }));

    fireEvent.pointerDown(box(4), onTile(4));
    fireEvent.pointerMove(document.body, onTile(6));
    fireEvent.pointerUp(document.body, onTile(6));

    expect(checkedTiles()).toEqual([1, 2, 3].map((day) => tileName(day)));
  });

  it('paints from a slide that starts sideways, then across rows as the finger moves down', async () => {
    await selectingSix();

    fireEvent.pointerDown(box(2), onTile(2, 'touch'));
    fireEvent.pointerMove(document.body, { ...onTile(2, 'touch'), clientX: 135, clientY: 52 });
    fireEvent.pointerMove(document.body, onTile(3, 'touch'));
    fireEvent.pointerMove(document.body, onTile(6, 'touch'));
    fireEvent.pointerUp(document.body, onTile(6, 'touch'));

    expect(checkedTiles()).toEqual([2, 3, 4, 5, 6].map((day) => tileName(day)));
  });

  it('paints from a slide that starts sideways to the left too', async () => {
    await selectingSix();

    fireEvent.pointerDown(box(3), onTile(3, 'touch'));
    fireEvent.pointerMove(document.body, onTile(2, 'touch'));
    fireEvent.pointerUp(document.body, onTile(2, 'touch'));

    expect(checkedTiles()).toEqual([2, 3].map((day) => tileName(day)));
  });

  it('leaves a slide that starts vertically to scroll, even when it turns sideways', async () => {
    await selectingSix();

    fireEvent.pointerDown(box(2), onTile(2, 'touch'));
    fireEvent.pointerMove(document.body, { ...onTile(2, 'touch'), clientX: 152, clientY: 70 });
    fireEvent.pointerMove(document.body, onTile(3, 'touch'));
    fireEvent.pointerUp(document.body, onTile(3, 'touch'));

    expect(checkedTiles()).toEqual([]);
  });

  it('waits for a slide to move past a few pixels before deciding', async () => {
    await selectingSix();

    fireEvent.pointerDown(box(2), onTile(2, 'touch'));
    fireEvent.pointerMove(document.body, { ...onTile(2, 'touch'), clientX: 151, clientY: 58 });
    fireEvent.pointerMove(document.body, onTile(3, 'touch'));
    fireEvent.pointerUp(document.body, onTile(3, 'touch'));

    expect(checkedTiles()).toEqual([2, 3].map((day) => tileName(day)));
  });

  it('decides a slide by its first move past a few pixels, not by a smaller one before it', async () => {
    await selectingSix();

    fireEvent.pointerDown(box(2), onTile(2, 'touch'));
    fireEvent.pointerMove(document.body, { ...onTile(2, 'touch'), clientX: 154, clientY: 52 });
    fireEvent.pointerMove(document.body, onTile(5, 'touch'));
    fireEvent.pointerUp(document.body, onTile(5, 'touch'));

    expect(checkedTiles()).toEqual([]);
  });

  it('forgets a slide the browser cancels before it decides', async () => {
    await selectingSix();

    fireEvent.pointerDown(box(2), onTile(2, 'touch'));
    fireEvent.pointerCancel(document.body, onTile(2, 'touch'));
    fireEvent.pointerMove(document.body, onTile(3, 'touch'));

    expect(checkedTiles()).toEqual([]);
  });

  it('takes no drag from a mouse button other than the primary one', async () => {
    await selectingSix();

    fireEvent.pointerDown(box(2), { ...onTile(2), button: 2 });
    fireEvent.pointerMove(document.body, onTile(3));
    fireEvent.pointerUp(document.body, onTile(3));

    expect(checkedTiles()).toEqual([]);
  });

  it('forgets a slide once the finger lifts before deciding', async () => {
    await selectingSix();

    fireEvent.pointerDown(box(2), onTile(2, 'touch'));
    fireEvent.pointerUp(document.body, onTile(2, 'touch'));
    fireEvent.pointerMove(document.body, onTile(3, 'touch'));

    expect(checkedTiles()).toEqual([]);
  });

  it('does nothing special with a sideways slide outside select mode', async () => {
    server.use(onePage(...sixOverTwoHeadings()));
    await openHidden();

    fireEvent.pointerDown(tile(tileName(2)), onTile(2, 'touch'));
    fireEvent.pointerMove(document.body, onTile(3, 'touch'));
    fireEvent.pointerUp(document.body, onTile(3, 'touch'));

    expect(screen.queryByRole('checkbox')).toBeNull();
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('turns select mode on from a long press, with the tile selected, and carries on into a drag', async () => {
    server.use(onePage(...sixOverTwoHeadings()));
    await openHidden();

    fireEvent.pointerDown(tile(tileName(2)), onTile(2, 'touch'));
    await advance(500);
    expect(checkedTiles()).toEqual([tileName(2)]);
    fireEvent.pointerMove(document.body, onTile(4, 'touch'));
    fireEvent.pointerUp(document.body, onTile(4, 'touch'));
    await advance(100);

    expect(checkedTiles()).toEqual([2, 3, 4].map((day) => tileName(day)));
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  describe('with a second finger on the screen', () => {
    const names = (...days: number[]) => days.map((day) => tileName(day));

    it('selects only what the first drags over, and carries on when the second lifts', async () => {
      await selectingSix();
      fireEvent.pointerDown(box(1), onTile(1, 'touch'));
      fireEvent.pointerMove(document.body, onTile(2, 'touch'));

      const second = secondFinger(onTile(6));
      second.down(box(6));
      second.move(onTile(5));
      expect(checkedTiles()).toEqual(names(1, 2));
      await second.lift(box(6));
      second.cancel();
      expect(checkedTiles()).toEqual(names(1, 2));

      fireEvent.pointerMove(document.body, onTile(3, 'touch'));
      fireEvent.pointerUp(document.body, onTile(3, 'touch'));
      expect(checkedTiles()).toEqual(names(1, 2, 3));
    });

    it('selects nothing from its tap on a tile or on Select all', async () => {
      await selectingSix();
      fireEvent.pointerDown(box(1), onTile(1, 'touch'));
      fireEvent.pointerMove(document.body, onTile(2, 'touch'));

      await secondFinger(onTile(6)).tap(box(6));
      await secondFinger(onTile(6)).tap(
        within(selectRow()).getByRole('button', { name: 'Select all' }),
      );

      expect(checkedTiles()).toEqual(names(1, 2));
    });

    it('lets only the first decide whether it slides or scrolls', async () => {
      await selectingSix();
      fireEvent.pointerDown(box(1), onTile(1, 'touch'));

      const second = secondFinger(onTile(6));
      second.down(box(6));
      second.move(onTile(5));
      await second.lift(box(6));
      expect(checkedTiles()).toEqual([]);

      fireEvent.pointerMove(document.body, onTile(2, 'touch'));
      expect(checkedTiles()).toEqual(names(1, 2));
    });

    it('keeps the drag that a long press began to the finger that pressed', async () => {
      server.use(onePage(...sixOverTwoHeadings()));
      await openHidden();
      fireEvent.pointerDown(tile(tileName(2)), onTile(2, 'touch'));
      await advance(500);

      const second = secondFinger(onTile(6));
      second.down(box(6));
      second.move(onTile(5));
      await second.lift(box(6));
      expect(checkedTiles()).toEqual(names(2));

      fireEvent.pointerMove(document.body, onTile(3, 'touch'));
      expect(checkedTiles()).toEqual(names(2, 3));
    });

    it('stops listening once the page is left, even with the first still down', async () => {
      server.use(onePage(...sixOverTwoHeadings()));
      const { router } = await openHidden();
      fireEvent.pointerDown(tile(tileName(1)), onTile(1, 'touch'));
      await act(() => router.navigate({ to: '/settings' }));
      const pressed = vi.fn();
      const stop = listen(document.body, 'pointerdown', pressed);

      secondFinger(onTile(6)).down(document.body);
      stop();

      expect(pressed).toHaveBeenCalledTimes(1);
    });

    it('takes the next touch once the first has lifted, even while the second rests', async () => {
      await selectingSix();
      fireEvent.pointerDown(box(1), onTile(1, 'touch'));
      fireEvent.pointerMove(document.body, onTile(2, 'touch'));
      const second = secondFinger(onTile(6));
      second.down(box(6));
      fireEvent.pointerUp(document.body, onTile(2, 'touch'));
      second.move(onTile(5));
      expect(checkedTiles()).toEqual(names(1, 2));

      await secondFinger(onTile(4), 3).tap(box(4));

      expect(checkedTiles()).toEqual(names(1, 2, 4));
    });
  });
});

describe('unhiding several', () => {
  let changed: HiddenSet[];

  beforeEach(() => {
    changed = [];
  });

  it.each(motions)(
    'settles with the unhidden memories gone, then back in their places on Undo, under %s',
    async (_, motion) => {
      motion();
      server.use(onePage(...firstFive()), setHiddenAnswers(changed));
      const { container } = await openHidden();
      await startSelecting();
      await user().click(box(2));
      await user().click(box(4));

      await unhideSelected();

      await waitFor(() => {
        expect(allTiles()).toEqual([1, 3, 5].map((day) => tileName(day)));
      });
      expect(await axeResults(container)).toHaveNoViolations();

      await user().click(await screen.findByRole('button', { name: 'Undo' }));

      await waitFor(() => {
        expect(allTiles()).toEqual([1, 2, 3, 4, 5].map((day) => tileName(day)));
      });
      expect(await axeResults(container)).toHaveNoViolations();
    },
  );

  it.each(motions)(
    'settles without the section its last memory left, the next section in place, under %s',
    async (_, motion) => {
      motion();
      server.use(
        onePage(hidden(1, at(11, 18, 9)), hidden(2, at(11, 5)), hidden(3, at(11, 4))),
        setHiddenAnswers(changed),
      );
      const { container } = await openHidden();
      expect(headings()).toEqual(['Today', 'This month']);
      await startSelecting();
      await user().click(box(1));

      await unhideSelected();

      await waitFor(() => {
        expect(headings()).toEqual(['This month']);
      });
      expect(tilesIn('This month')).toEqual([tileName(2), tileName(3)]);
      expect(await axeResults(container)).toHaveNoViolations();
    },
  );

  it('asks first, naming the count, even for one memory, and changes nothing on Cancel', async () => {
    server.use(onePage(...firstFive()), setHiddenAnswers(changed));
    const { container } = await openHidden();
    await startSelecting();
    await user().click(box(2));

    await user().click(selectionBar() as HTMLElement);

    expect(confirmation()).toHaveAccessibleName('Unhide 1 memory?');
    expect(confirmation()).toHaveTextContent("It'll be back in your stories.");
    expect(await axeResults(container.ownerDocument.body)).toHaveNoViolations();
    await user().click(within(confirmation()).getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(checkedTiles()).toEqual([tileName(2)]);
    expect(changed).toEqual([]);
  });

  it('stays open on a second tap within half a second of the first, and closes on a tap outside after it', async () => {
    server.use(onePage(...firstFive()), setHiddenAnswers(changed));
    await openHidden();
    await startSelecting();
    await user().click(box(2));
    await user().click(selectionBar() as HTMLElement);

    await advance(499);
    await user().click(document.body);

    expect(confirmation()).toHaveAccessibleName('Unhide 1 memory?');

    await advance(1);
    await user().click(document.body);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(checkedTiles()).toEqual([tileName(2)]);
    expect(changed).toEqual([]);
  });

  it.each(motions)('is gone once Unhide is cancelled under %s', async (_, motion) => {
    motion();
    server.use(onePage(...firstFive()), setHiddenAnswers(changed));
    const { container } = await openHidden();
    await startSelecting();
    await user().click(box(2));
    await user().click(selectionBar() as HTMLElement);

    await user().click(within(confirmation()).getByRole('button', { name: 'Cancel' }));

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(checkedTiles()).toEqual([tileName(2)]);
    expect(await axeResults(container.ownerDocument.body)).toHaveNoViolations();
  });

  it('keeps its count while it closes', async () => {
    server.use(onePage(...firstFive()), setHiddenAnswers(changed));
    const exits = holdExits();
    await openHidden();
    await startSelecting();
    await user().click(box(2));
    await user().click(box(4));
    await user().click(selectionBar() as HTMLElement);

    await user().click(within(confirmation()).getByRole('button', { name: 'Cancel' }));

    expect(confirmation()).toHaveAccessibleName('Unhide 2 memories?');
    await user().click(within(confirmation()).getByRole('button', { name: 'Unhide' }));
    exits.finish();
    await advance(0);
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(changed).toEqual([]);
  });

  it('takes them out at once, unhides them, ends select mode and offers Undo', async () => {
    let answer = (): void => undefined;
    const answered = new Promise<void>((resolve) => {
      answer = resolve;
    });
    server.use(
      onePage(...firstFive()),
      setHiddenAnswers(changed, async ({ ids }) => {
        await answered;
        return ids;
      }),
    );
    await openHidden();
    await startSelecting();
    await user().click(box(2));
    await user().click(box(4));
    await user().click(selectionBar() as HTMLElement);
    expect(confirmation()).toHaveAccessibleName('Unhide 2 memories?');
    expect(confirmation()).toHaveTextContent("They'll be back in your stories.");

    await user().click(within(confirmation()).getByRole('button', { name: 'Unhide' }));

    await waitFor(() => {
      expect(
        screen.getAllByRole('checkbox').map((tile) => tile.getAttribute('aria-label')),
      ).toEqual([1, 3, 5].map((day) => tileName(day)));
    });
    answer();
    expect(await toast('2 memories unhidden')).toBeVisible();
    expect(changed).toEqual([{ ids: [id(2), id(4)], hidden: false }]);
    expect(screen.queryByRole('checkbox')).toBeNull();
    expect(allTiles()).toEqual([1, 3, 5].map((day) => tileName(day)));
  });

  it('puts them back in their places on Undo, hiding them again', async () => {
    server.use(onePage(...firstFive()), setHiddenAnswers(changed));
    await openHidden();
    await startSelecting();
    await user().click(box(2));
    await user().click(box(4));
    await unhideSelected();

    await user().click(await screen.findByRole('button', { name: 'Undo' }));

    expect(allTiles()).toEqual([1, 2, 3, 4, 5].map((day) => tileName(day)));
    await waitFor(() => {
      expect(changed).toEqual([
        { ids: [id(2), id(4)], hidden: false },
        { ids: [id(2), id(4)], hidden: true },
      ]);
    });
  });

  it('offers Undo for them only, one unhidden before staying out', async () => {
    server.use(onePage(...firstFive()), setHiddenAnswers(changed));
    await openHidden();
    await openViewer(tileName(1));
    await user().click(within(viewer()).getByRole('button', { name: 'Unhide' }));
    await user().keyboard('{Escape}');
    await startSelecting();
    await user().click(box(2));
    await user().click(box(4));
    await unhideSelected();
    expect(await toast('2 memories unhidden')).toBeVisible();
    await toastsLeft();

    await user().click(screen.getByRole('button', { name: 'Undo' }));

    await waitFor(() => {
      expect(changed).toEqual([
        { ids: [id(2), id(4)], hidden: false },
        { ids: [id(2), id(4)], hidden: true },
      ]);
    });
    expect(allTiles()).toEqual([2, 3, 4, 5].map((day) => tileName(day)));
    expect(sent).toEqual([{ id: id(1), body: { hidden: false } }]);
  });

  it('takes them out again, counting them, when Undo fails', async () => {
    server.use(
      onePage(...firstFive()),
      setHiddenAnswers(changed, ({ ids, hidden }) => (hidden ? fails() : ids)),
    );
    await openHidden();
    await startSelecting();
    await user().click(box(2));
    await unhideSelected();

    await user().click(await screen.findByRole('button', { name: 'Undo' }));

    expect(await toast("Couldn't save 1 memory. Try again.")).toBeVisible();
    await waitFor(() => {
      expect(allTiles()).toEqual([1, 3, 4, 5].map((day) => tileName(day)));
    });
  });

  it('keeps out what the server skipped, counting only what it unhid', async () => {
    server.use(
      onePage(...firstFive()),
      setHiddenAnswers(changed, ({ ids }) => ids.slice(0, 1)),
    );
    await openHidden();
    await startSelecting();
    await user().click(box(2));
    await user().click(box(4));

    await unhideSelected();

    expect(await toast('1 memory unhidden')).toBeVisible();
    await waitFor(() => {
      expect(screen.queryByRole('checkbox')).toBeNull();
    });
    expect(allTiles()).toEqual([1, 3, 5].map((day) => tileName(day)));
  });

  it('keeps out on Undo what the server no longer hides', async () => {
    server.use(
      onePage(...firstFive()),
      setHiddenAnswers(changed, ({ ids, hidden }) => (hidden ? ids.slice(1) : ids)),
    );
    await openHidden();
    await startSelecting();
    await user().click(box(2));
    await user().click(box(4));
    await unhideSelected();

    await user().click(await screen.findByRole('button', { name: 'Undo' }));

    await waitFor(() => {
      expect(allTiles()).toEqual([1, 3, 4, 5].map((day) => tileName(day)));
    });
    expect(screen.queryByText(/^Couldn't save/)).toBeNull();
  });

  it('marks the days and bursts stale once a part is unhidden, so stories reload', async () => {
    server.use(onePage(...firstFive()), setHiddenAnswers(changed));
    const { router } = await openHidden();
    const { queryClient } = router.options.context;
    queryClient.setQueryData(['on-this-day', '2026-11-18'], { years: [] });
    queryClient.setQueryData(['burst', 'b1'], []);
    await startSelecting();
    await user().click(box(2));

    await unhideSelected();

    await waitFor(() => {
      expect(
        [
          ['on-this-day', '2026-11-18'],
          ['burst', 'b1'],
        ].map((key) => queryClient.getQueryState(key)?.isInvalidated),
      ).toEqual([true, true]);
    });
  });

  it('sends more than a thousand in parts of a thousand, one after another', async () => {
    const all = many(1001);
    server.use(onePage(...all), setHiddenAnswers(changed));
    await openHidden();
    await startSelecting();
    await user().click(within(selectRow()).getByRole('button', { name: 'Select all' }));
    expect(selectionBar()).toHaveTextContent('Unhide 1001');

    await unhideSelected();

    expect(await toast('1001 memories unhidden')).toBeVisible();
    expect(changed.map(({ ids }) => ids.length)).toEqual([1000, 1]);
    expect(changed.flatMap(({ ids }) => ids)).toEqual(all.map(({ asset }) => asset.id));
    expect(screen.getByText('Nothing here yet.')).toBeVisible();
  }, 30_000);

  it('counts what an Undo failed to save after a part was sent', async () => {
    const all = many(1001);
    server.use(
      onePage(...all),
      setHiddenAnswers(changed, ({ ids, hidden }) =>
        hidden && changed.length === 4 ? problemResponse(503, 'service_unavailable') : ids,
      ),
    );
    await openHidden();
    await startSelecting();
    await user().click(within(selectRow()).getByRole('button', { name: 'Select all' }));
    await unhideSelected();

    await user().click(await screen.findByRole('button', { name: 'Undo' }));

    expect(await toast("Couldn't save 1 memory. Try again.")).toBeVisible();
    expect(changed.map(({ ids }) => ids.length)).toEqual([1000, 1, 1000, 1]);
  }, 30_000);

  it('stops at a failed part, keeping the rest in the grid and selected', async () => {
    const all = many(1002);
    server.use(
      onePage(...all),
      setHiddenAnswers(changed, ({ ids }) => (changed.length === 1 ? ids : fails())),
    );
    await openHidden();
    await startSelecting();
    await user().click(within(selectRow()).getByRole('button', { name: 'Select all' }));

    await unhideSelected();

    expect(await toast("Couldn't unhide 2 memories. Try again.")).toBeVisible();
    expect(await toast('1000 memories unhidden')).toBeVisible();
    expect(changed.map(({ ids }) => ids.length)).toEqual([1000, 2]);
    expect(screen.getAllByRole('checkbox')).toHaveLength(2);
    expect(checkedTiles()).toHaveLength(2);
    expect(selectionBar()).toHaveTextContent('Unhide 2');
  }, 30_000);

  it('keeps everything in the grid and selected, saying so, when the first part fails', async () => {
    server.use(
      onePage(...firstFive()),
      setHiddenAnswers(changed, () => fails()),
    );
    await openHidden();
    await startSelecting();
    await user().click(box(2));

    await unhideSelected();

    expect(await toast("Couldn't unhide 1 memory. Try again.")).toBeVisible();
    expect(checkedTiles()).toEqual([tileName(2)]);
    expect(screen.queryByText(/unhidden$/)).toBeNull();
  });

  it('says the server is temporarily unavailable when Undo fails with 503', async () => {
    server.use(
      onePage(...firstFive()),
      setHiddenAnswers(changed, ({ ids, hidden }) =>
        hidden ? problemResponse(503, 'service_unavailable') : ids,
      ),
    );
    await openHidden();
    await startSelecting();
    await user().click(box(2));
    await unhideSelected();

    await user().click(await screen.findByRole('button', { name: 'Undo' }));

    expect(await toast('Anichron is temporarily unavailable. Try again shortly.')).toBeVisible();
    await waitFor(() => {
      expect(allTiles()).toEqual([1, 3, 4, 5].map((day) => tileName(day)));
    });
  });

  it('says the server is temporarily unavailable when it answers 503 on a full failure', async () => {
    server.use(
      onePage(...firstFive()),
      setHiddenAnswers(changed, () => problemResponse(503, 'service_unavailable')),
    );
    const { container } = await openHidden();
    await startSelecting();
    await user().click(box(2));

    await unhideSelected();

    expect(await toast('Anichron is temporarily unavailable. Try again shortly.')).toBeVisible();
    expect(checkedTiles()).toEqual([tileName(2)]);
    expect(screen.queryByText(/unhidden$/)).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });
});
