import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { problemResponse, refreshSucceeds } from '../../test/handlers/auth';
import {
  hold,
  memory,
  onThisDayAnswers,
  proxyUrl,
  recentDaysAnswers,
  recentDaysOf,
  yearGroup,
} from '../../test/handlers/flashbacks';
import { browserHistoryAt } from '../../test/browser-history';
import { drag, swipe } from '../../test/drag';
import { holdProxy, stalledProxy } from '../../test/handlers/proxies';
import { keptSource } from '../../test/object-urls';
import { holdPicture } from '../../test/pictures';
import { reduceMotion } from '../../test/reduced-motion';
import { renderApp } from '../../test/render-app';
import { server } from '../../test/server';
import { advance } from '../../test/time';

const id = (date: string, n = 0) =>
  `0199a1b2-c3d4-7e5f-8a9b-${String(n)}000${date.replaceAll('-', '')}`;
const onDay = (date: string, year: number, seed = 0) =>
  yearGroup(year, memory(id(date, seed), year), memory(id(date, seed + 1), year));
const preview = (assetId: string) => keptSource(proxyUrl(assetId, 'preview'));

const growMilliseconds = 400;
const closeMilliseconds = 400;
const frameMilliseconds = 16;
const memoryMilliseconds = 5000;

interface Box {
  x: number;
  y: number;
  width: number;
  height: number;
}
const fullScreen = { x: 0, y: 0, width: 1024, height: 768 };
const thumbnailBox = { x: 16, y: 100, width: 256, height: 192 };
const pulledBox = { x: 256, y: 400, width: 512, height: 384 };

type Answer = ReturnType<typeof yearGroup>[] | Promise<Response> | (() => Response);
let days: Record<string, Answer>;
let storyBox: Box;

const story = () => screen.getByRole('dialog');
const close = () => within(story()).getByRole('button', { name: 'Close' });
const middle = () =>
  within(story()).getByRole('button', { name: 'Previous' }).nextElementSibling as HTMLElement;
const shownPicture = () => story().querySelector('img[src^="memory:"]') as HTMLImageElement;
const segment = (index: number) => story().querySelectorAll('ol > li > span')[index];
const todayCard = () => screen.findByRole('link', { name: 'On This Day, 11 Nov, not seen yet' });
const yesterday = () => screen.findByRole('link', { name: 'Yesterday, not seen yet' });
const closing = () => document.querySelector<HTMLElement>('[data-closing]');
function shrinking() {
  const element = closing();
  if (!element) throw new Error('Nothing is closing.');
  return element;
}
const tappedPicture = () =>
  story().querySelector(`img[src="${proxyUrl(id('2026-11-11'), 'thumbnail')}"]`);
const growth = () => story().querySelector<HTMLElement>('[data-entrance]');

function heldDay(date: string, years: ReturnType<typeof yearGroup>[]) {
  const answer = hold();
  days[date] = answer.until.then(() => Response.json({ date, years }));
  return answer;
}

function springsBackOnBack() {
  const back = window.history.back.bind(window.history);
  vi.spyOn(window.history, 'back').mockImplementation(() => {
    storyBox = fullScreen;
    back();
  });
}

async function appeared() {
  for (let tries = 0; !screen.queryByRole('dialog'); tries++) {
    if (tries > 100) throw new Error('The story never appeared.');
    await advance(0);
  }
}

async function opened() {
  const dialog = await screen.findByRole('dialog');
  await waitFor(() => {
    expect(shownPicture()).not.toBeNull();
  });
  fireEvent.load(shownPicture());
  await advance(0);
  return dialog;
}

function hidden(element: HTMLElement | null): boolean {
  return element !== null && (element.style.opacity === '0' || hidden(element.parentElement));
}

async function landed() {
  for (let waited = 0; hidden(close()); waited++) {
    if (waited > growMilliseconds + frameMilliseconds) throw new Error('The story never landed.');
    await advance(1);
  }
}

async function tapped(link: Promise<HTMLElement>) {
  fireEvent.click(await link);
  await opened();
  await landed();
}

beforeEach(() => {
  days = { '2026-11-11': [onDay('2026-11-11', 2025)], '2026-11-10': [onDay('2026-11-10', 2024)] };
  storyBox = fullScreen;
  vi.setSystemTime(new Date(2026, 10, 11, 8));
  server.use(
    refreshSucceeds(),
    onThisDayAnswers((date) => {
      const answer = days[date] ?? [];
      return typeof answer === 'function' ? answer() : answer;
    }),
    recentDaysAnswers(
      recentDaysOf((date) => {
        const answer = days[date];
        return Array.isArray(answer) ? answer : [onDay(date, 2024)];
      }),
    ),
  );
  vi.spyOn(Element.prototype, 'getBoundingClientRect').mockImplementation(function (this: Element) {
    return DOMRect.fromRect(this.closest('a') ? thumbnailBox : storyBox);
  });
});

describe('a story opened by a tap', () => {
  it('grows from the thumbnail, showing only its picture, then its controls once it lands', async () => {
    renderApp('/');

    fireEvent.click(await todayCard());
    await appeared();

    expect(growth()).toHaveAttribute('data-entrance', 'grow');
    expect((growth() as HTMLElement).style.transform).toBe(
      'translateX(16px) translateY(100px) scale(0.25)',
    );
    await opened();
    expect(close()).not.toBeVisible();
    expect(within(story()).getByText('1 year ago, today')).not.toBeVisible();
    expect(tappedPicture()).toBeVisible();
    await advance(growMilliseconds + frameMilliseconds);
    expect(tappedPicture()).not.toBeVisible();
    expect((growth() as HTMLElement).style.transform).toBe('none');
    expect(close()).toBeVisible();
    expect(within(story()).getByText('1 year ago, today')).toBeVisible();
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it('puts focus in the story as it opens', async () => {
    renderApp('/');

    fireEvent.click(await todayCard());
    await opened();

    expect(within(story()).getByRole('button', { name: 'Pause' })).toHaveFocus();
  });

  it("starts its first memory's time once it lands", async () => {
    renderApp('/');

    await tapped(todayCard());
    await advance(memoryMilliseconds - 1);
    expect(segment(0)).toHaveAttribute('data-state', 'playing');

    await advance(1);
    expect(segment(1)).toHaveAttribute('data-state', 'playing');
  });

  it('grows from a recent day the same way', async () => {
    renderApp('/');

    fireEvent.click(await yesterday());
    await opened();

    expect(growth()).toHaveAttribute('data-entrance', 'grow');
    expect(close()).not.toBeVisible();
  });

  it('only fades in from a click that opens elsewhere', async () => {
    renderApp('/');
    const link = await yesterday();

    fireEvent.click(link, { button: 1 });
    fireEvent.click(link, { ctrlKey: true });
    fireEvent.click(link, { metaKey: true });
    fireEvent.click(link, { shiftKey: true });
    fireEvent.click(link, { altKey: true });
    await advance(0);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(link).toHaveAttribute('aria-busy', 'false');
  });

  it('keeps the ring on the thumbnail, showing nothing over the page, until its day arrives', async () => {
    const answer = heldDay('2026-11-10', [onDay('2026-11-10', 2024)]);
    renderApp('/');
    const link = await yesterday();

    fireEvent.click(link);
    await advance(1000);

    expect(link).toHaveAttribute('aria-busy', 'true');
    expect(
      screen.getByRole('link', { name: 'On This Day, 11 Nov, not seen yet', hidden: true }),
    ).toHaveAttribute('aria-busy', 'false');
    expect(within(story()).queryByRole('button', { name: 'Close' })).toBeNull();
    answer.release();
    await opened();
    expect(link).toHaveAttribute('aria-busy', 'false');
    expect(growth()).toHaveAttribute('data-entrance', 'grow');
  });

  it('never grows a day that fails, and fades in when Try again brings it', async () => {
    days['2026-11-10'] = () => problemResponse(500, 'internal_error');
    renderApp('/');
    const link = await yesterday();

    fireEvent.click(link);
    await advance(6000);
    expect(link).toHaveAttribute('aria-busy', 'true');
    await advance(2000);

    expect(await screen.findByText("Couldn't load this day.")).toBeVisible();
    expect(link).toHaveAttribute('aria-busy', 'false');
    days['2026-11-10'] = [onDay('2026-11-10', 2024)];
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    await opened();
    expect(growth()).toHaveAttribute('data-entrance', 'fade');
    expect(close()).toBeVisible();
  });

  it('keeps Today on the year it showed, with its ring, until the story opens', async () => {
    days['2026-11-11'] = [
      onDay('2026-11-11', 2025),
      onDay('2026-11-11', 2024, 2),
      onDay('2026-11-11', 2023, 4),
    ];
    holdPicture(proxyUrl(id('2026-11-11'), 'thumbnail')).fail();
    const picture = holdProxy(proxyUrl(id('2026-11-11'), 'preview'));
    server.use(picture.handler);
    renderApp('/');
    const card = await todayCard();
    await advance(4000);
    const shownBefore = card.querySelector('[data-shown] img')?.getAttribute('src');

    fireEvent.click(card);
    await advance(9000);

    expect(card).toHaveAttribute('aria-busy', 'true');
    expect(card.querySelector('[data-shown] img')?.getAttribute('src')).toBe(shownBefore);
    expect(screen.queryByRole('dialog')).toBeNull();
    picture.release();
    expect(await screen.findByRole('dialog')).toBeVisible();
  });
});

describe('a story opened without a tap', () => {
  it('fades in with its controls showing and its time running', async () => {
    renderApp('/day/2026-11-11?year=2025');

    await opened();

    expect(growth()).toHaveAttribute('data-entrance', 'fade');
    expect(close()).toBeVisible();
    await advance(memoryMilliseconds);
    expect(segment(1)).toHaveAttribute('data-state', 'playing');
  });

  it('fades out when it closes', async () => {
    renderApp('/day/2026-11-11?year=2025');
    await opened();

    fireEvent.click(close());
    await advance(0);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(shrinking().style.transform).toBe('');
    expect(shrinking().style.opacity).toBe('1');
    await advance(closeMilliseconds);
    expect(shrinking().style.opacity).toBe('0');
    await advance(frameMilliseconds);
    expect(closing()).toBeNull();
  });

  it('fades in when a tapped story was left on its way in and comes back with Forward', async () => {
    const answer = heldDay('2026-11-10', [onDay('2026-11-10', 2024)]);
    const { router } = renderApp('/');
    const link = await yesterday();
    fireEvent.click(link);
    await advance(0);
    act(() => {
      router.history.back();
    });
    await advance(0);
    expect(link).toHaveAttribute('aria-busy', 'false');
    answer.release();

    act(() => {
      router.history.forward();
    });
    await opened();

    expect(growth()).toHaveAttribute('data-entrance', 'fade');
  });
});

describe('a story the tap did not ask for', () => {
  it('fades in when another year of the tapped day opens', async () => {
    const answer = heldDay('2026-11-10', [onDay('2026-11-10', 2024), onDay('2026-11-10', 2023, 2)]);
    const { router } = renderApp('/');
    fireEvent.click(await yesterday());
    await advance(0);

    await act(() =>
      router.navigate({ to: '/day/$date', params: { date: '2026-11-10' }, search: { year: 2023 } }),
    );
    answer.release();
    await opened();

    expect(growth()).toHaveAttribute('data-entrance', 'fade');
  });
});

describe('under reduced motion', () => {
  it('fades a tapped story in and out, with no scaling', async () => {
    reduceMotion();
    renderApp('/');

    fireEvent.click(await todayCard());
    await opened();

    expect(growth()).toHaveAttribute('data-entrance', 'fade');
    expect(close()).toBeVisible();
    fireEvent.click(close());
    await advance(0);
    expect(shrinking().style.transform).toBe('');
    expect(shrinking().style.opacity).toBe('1');
  });
});

describe('a tapped story closing', () => {
  it('shrinks from full screen back into its thumbnail with the close button', async () => {
    renderApp('/');
    await tapped(todayCard());

    fireEvent.click(close());
    await advance(0);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(shrinking().querySelector('img')).toHaveAttribute('src', preview(id('2026-11-11')));
    expect(shrinking().style.transform).toBe('translate(0px) scale(1)');
    expect(shrinking().style.opacity).toBe('1');
    await advance(closeMilliseconds);
    expect(shrinking().style.transform).toBe('translate(16px, 100px) scale(0.25)');
    expect(shrinking().style.opacity).toBe('0');
    await advance(frameMilliseconds);
    expect(closing()).toBeNull();
    expect(await todayCard()).toBeVisible();
  });

  it('still shrinks after its address changed while it played', async () => {
    const { router } = renderApp('/');
    await tapped(todayCard());

    await act(() =>
      router.navigate({ to: '/day/$date', params: { date: '2026-11-11' }, search: { year: 2024 } }),
    );
    fireEvent.click(close());
    await advance(0);

    expect(shrinking().style.transform).toBe('translate(0px) scale(1)');
  });

  it('shrinks the same way on Back', async () => {
    const { router } = renderApp('/');
    await tapped(todayCard());

    act(() => {
      router.history.back();
    });
    await advance(0);

    expect(shrinking().style.transform).toBe('translate(0px) scale(1)');
    await advance(closeMilliseconds);
    expect(shrinking().style.transform).toBe('translate(16px, 100px) scale(0.25)');
  });

  it('starts from where a pull let go, not from where it springs back to', async () => {
    renderApp('/', { history: browserHistoryAt('/') });
    await tapped(todayCard());
    await drag(0, 400, middle(), 500);
    storyBox = pulledBox;
    springsBackOnBack();

    fireEvent.pointerUp(middle(), {
      clientX: 200,
      clientY: 700,
      pointerId: 1,
      isPrimary: true,
      button: 0,
    });
    for (let turn = 0; turn < 5; turn++) await advance(10);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(shrinking().style.transform).toBe('translate(256px, 400px) scale(0.5)');
  });

  it('forgets a pull that sprang back', async () => {
    renderApp('/');
    await tapped(todayCard());
    storyBox = pulledBox;
    await swipe(0, 100, middle(), 500);
    storyBox = fullScreen;

    fireEvent.click(close());
    await advance(0);

    expect(shrinking().style.transform).toBe('translate(0px) scale(1)');
  });

  it('shows the memory it was on as it leaves', async () => {
    renderApp('/');
    await tapped(todayCard());
    await advance(memoryMilliseconds);
    await waitFor(() => {
      expect(shownPicture()).toHaveAttribute('src', preview(id('2026-11-11', 1)));
    });

    fireEvent.click(close());
    await advance(0);

    expect(shrinking().querySelector('img')).toHaveAttribute('src', preview(id('2026-11-11', 1)));
  });

  it('eases and stays where it lands until it goes', async () => {
    renderApp('/');
    await tapped(todayCard());

    fireEvent.click(close());
    await advance(0);

    expect(shrinking().style.animationTimingFunction).toBe('cubic-bezier(0.42, 0, 0.58, 1)');
  });

  it('keeps the picture it shrinks until it lands', async () => {
    const { router } = renderApp('/');
    await tapped(todayCard());
    const { downloads } = router.options.context.api.media;
    const url = proxyUrl(id('2026-11-11'), 'preview');

    fireEvent.click(close());
    await advance(closeMilliseconds);

    expect(downloads.sourceOf(url)).toBe(preview(id('2026-11-11')));
    await advance(frameMilliseconds);
    expect(downloads.sourceOf(url)).toBeNull();
  });

  it('shrinks with no picture, and stops loading it, when its picture had not arrived', async () => {
    const aborted: string[] = [];
    const received: string[] = [];
    const second = proxyUrl(id('2026-11-11', 1), 'preview');
    server.use(stalledProxy(second, aborted, received));
    renderApp('/');
    await tapped(todayCard());
    fireEvent.click(within(story()).getByRole('button', { name: 'Next' }));
    await advance(0);

    fireEvent.click(close());
    await advance(0);

    expect(shrinking().querySelector('img')).toBeNull();
    await advance(closeMilliseconds);
    expect(aborted).toEqual([second]);
    expect(received.filter((url) => url === second)).toHaveLength(1);
  });

  it('ends when Forward opens the story again, which then fades in', async () => {
    const { router } = renderApp('/');
    await tapped(todayCard());
    fireEvent.click(close());
    await advance(0);

    act(() => {
      router.history.forward();
    });
    await opened();

    expect(closing()).toBeNull();
    expect(growth()).toHaveAttribute('data-entrance', 'fade');
  });

  it('ends when the page leaves home, and goes on when only the address changes', async () => {
    const { router } = renderApp('/');
    await tapped(todayCard());
    fireEvent.click(close());
    await advance(0);

    await act(() => router.navigate({ to: '/', search: { earlier: 1 } }));
    expect(closing()).not.toBeNull();
    await act(() => router.navigate({ to: '/settings' }));
    await act(() => router.navigate({ to: '/' }));

    expect(await todayCard()).toBeVisible();
    expect(closing()).toBeNull();
  });

  it('leaves a thumbnail tapped while it shrank waiting with its ring', async () => {
    renderApp('/');
    await tapped(todayCard());
    fireEvent.click(close());
    await advance(0);
    const answer = heldDay('2026-11-10', [onDay('2026-11-10', 2024)]);
    const link = await yesterday();

    fireEvent.click(link);
    await advance(closeMilliseconds + frameMilliseconds);

    expect(link).toHaveAttribute('aria-busy', 'true');
    answer.release();
  });

  it('stops shrinking when another thumbnail is tapped', async () => {
    renderApp('/');
    await tapped(todayCard());
    fireEvent.click(close());
    await advance(0);

    fireEvent.click(await yesterday());

    expect(closing()).toBeNull();
  });

  it('leaves no closing picture when it goes elsewhere than home', async () => {
    const { router } = renderApp('/');
    await tapped(todayCard());

    await act(() => router.navigate({ to: '/settings' }));
    await act(() => router.navigate({ to: '/' }));

    expect(await todayCard()).toBeVisible();
    expect(closing()).toBeNull();
  });
});
