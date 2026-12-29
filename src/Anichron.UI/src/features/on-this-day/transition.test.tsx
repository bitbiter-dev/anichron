import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { problemResponse, refreshSucceeds } from '../../test/handlers/auth';
import { sessionWith } from '../../test/handlers/profile';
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
import { perSchemeThemeColourTags, surfaceColour, themeColourTags } from '../../test/index-head';
import { reduceMotion } from '../../test/reduced-motion';
import { renderApp } from '../../test/render-app';
import { dayKey } from './day';
import { secondFinger } from '../../test/second-finger';
import { server } from '../../test/server';
import { advance, user } from '../../test/time';

const id = (date: string, n = 0) =>
  `0199a1b2-c3d4-7e5f-8a9b-${String(n)}000${date.replaceAll('-', '')}`;
const onDay = (date: string, year: number, seed = 0) =>
  yearGroup(year, memory(id(date, seed), year), memory(id(date, seed + 1), year));
const preview = (assetId: string) => keptSource(proxyUrl(assetId, 'preview'));

const popMilliseconds = 350;
const closeMilliseconds = 250;
const fadeOutMilliseconds = 400;
const quintOut = 'cubic-bezier(0.22, 1, 0.36, 1)';
const frameMilliseconds = 16;
const memoryMilliseconds = 5000;

interface Box {
  x: number;
  y: number;
  width: number;
  height: number;
}
const fullScreen = { x: 0, y: 0, width: 1024, height: 768 };
const tappedBox = { x: 16, y: 100, width: 256, height: 192 };
const pulledBox = { x: 256, y: 400, width: 512, height: 384 };

type Answer = ReturnType<typeof yearGroup>[] | Promise<Response> | (() => Response);
let days: Record<string, Answer>;
let storyBox: Box;
let thumbnailBox: Box;

const story = () => screen.getByRole('dialog');
const close = () => within(story()).getByRole('button', { name: 'Close' });
const middle = () =>
  within(story()).getByRole('button', { name: 'Previous' }).nextElementSibling as HTMLElement;
const shownPicture = () => story().querySelector('img[src^="memory:"]') as HTMLImageElement;
const segment = (index: number) => story().querySelectorAll('ol > li > span')[index];
const todayCard = () => screen.findByRole('link', { name: 'On This Day, 11 Nov, not seen yet' });
const yesterday = () => screen.findByRole('link', { name: 'Yesterday, not seen yet' });
const closing = () => document.querySelector<HTMLElement>('[data-closing]');
const thumbnailOf = (link: HTMLElement) => link.querySelector('[data-thumbnail]') as HTMLElement;
const pressedIn = 'duration-(--duration-press-in)';
function shrinking() {
  const element = closing();
  if (!element) throw new Error('Nothing is closing.');
  return element;
}
const growth = () => story().querySelector<HTMLElement>('[data-entrance]');
const standIn = () => story().querySelector<HTMLElement>('[data-pop]');
const shrinkingFrame = () => shrinking().querySelector('[data-pop]') as HTMLElement;

const fadingCard = () => shrinking().querySelector('[data-card]') as HTMLElement;
const dimmed = () => Number((shrinking().firstElementChild as HTMLElement).style.opacity);

const px = (value: string) => parseFloat(value);
function expectBox(frame: HTMLElement, box: Box) {
  const { left, top, width, height } = frame.style;
  expect([left, top, width, height].map(px)).toEqual(
    [box.x, box.y, box.width, box.height].map((value): unknown => expect.closeTo(value, 2)),
  );
}
function expectPicture(frame: HTMLElement, width: number, height: number) {
  const picture = frame.firstElementChild as HTMLElement;
  expect([px(picture.style.width), px(picture.style.height)]).toEqual([
    expect.closeTo(width, 2),
    expect.closeTo(height, 2),
  ]);
}

function heldDay(date: string, years: ReturnType<typeof yearGroup>[]) {
  const answer = hold();
  days[date] = answer.until.then(() => Response.json({ date, years }));
  return answer;
}

async function left() {
  for (let turn = 0; turn < 5; turn++) await advance(10);
}

async function letGo(pulled = 400) {
  fireEvent.pointerUp(middle(), {
    clientX: 200,
    clientY: 300 + pulled,
    pointerId: 1,
    isPrimary: true,
    button: 0,
  });
  await left();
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
    if (waited > popMilliseconds + frameMilliseconds) throw new Error('The story never landed.');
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
  thumbnailBox = tappedBox;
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
  vi.spyOn(HTMLImageElement.prototype, 'naturalWidth', 'get').mockReturnValue(400);
  vi.spyOn(HTMLImageElement.prototype, 'naturalHeight', 'get').mockReturnValue(300);
});

describe('a story opened by a tap', () => {
  it('pops its frame from the thumbnail to the full screen, its picture from the crop to whole', async () => {
    renderApp('/');

    fireEvent.click(await todayCard());
    await appeared();

    expect(growth()).toHaveAttribute('data-entrance', 'pop');
    const frame = standIn() as HTMLElement;
    expectBox(frame, thumbnailBox);
    expectPicture(frame, 256 / 0.9, 192 / 0.9);
    expect(frame.style.borderRadius).toBe('0px');
    expect(frame.style.animationTimingFunction).toBe(quintOut);
    await advance(popMilliseconds - 1);
    expectBox(frame, thumbnailBox);
    await advance(1);
    expectBox(frame, fullScreen);
    expectPicture(frame, 1024, 768);
    expect(frame.style.borderRadius).toBe('0px');
  });

  it('fits a wide picture to the width of the screen', async () => {
    vi.spyOn(HTMLImageElement.prototype, 'naturalWidth', 'get').mockReturnValue(800);
    vi.spyOn(HTMLImageElement.prototype, 'naturalHeight', 'get').mockReturnValue(300);
    renderApp('/');

    fireEvent.click(await todayCard());
    await appeared();
    await advance(popMilliseconds);

    expectPicture(standIn() as HTMLElement, 1024, 384);
  });

  it("crops a recent day's picture by its own shape", async () => {
    vi.spyOn(HTMLImageElement.prototype, 'naturalWidth', 'get').mockReturnValue(300);
    vi.spyOn(HTMLImageElement.prototype, 'naturalHeight', 'get').mockReturnValue(400);
    renderApp('/');

    fireEvent.click(await yesterday());
    await opened();

    expectPicture(standIn() as HTMLElement, 256 / 0.9, (256 / 0.9) * (4 / 3));
  });

  it('crops by the thumbnail itself while its picture has no size yet', async () => {
    vi.spyOn(HTMLImageElement.prototype, 'naturalWidth', 'get').mockReturnValue(0);
    renderApp('/');

    fireEvent.click(await yesterday());
    await opened();

    expectPicture(standIn() as HTMLElement, 256 / 0.9, 192 / 0.9);
  });

  it('shows only the frame while it pops, then the story with its controls once it lands', async () => {
    renderApp('/');

    fireEvent.click(await todayCard());
    await opened();

    expect(growth()).not.toBeVisible();
    expect(growth()?.style.pointerEvents).toBe('none');
    expect(close()).not.toBeVisible();
    expect(standIn()).toBeVisible();
    expect(standIn()?.querySelector('img')).toHaveAttribute(
      'src',
      proxyUrl(id('2026-11-11'), 'thumbnail'),
    );
    await advance(popMilliseconds + frameMilliseconds);
    expect(standIn()).not.toBeVisible();
    expect(growth()).toBeVisible();
    expect(close()).toBeVisible();
    expect(within(story()).getByText('1 year ago, today')).toBeVisible();
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it('crops the picture of a thumbnail shaped unlike it to the middle of the shown part', async () => {
    vi.spyOn(HTMLImageElement.prototype, 'naturalWidth', 'get').mockReturnValue(300);
    vi.spyOn(HTMLImageElement.prototype, 'naturalHeight', 'get').mockReturnValue(400);
    renderApp('/');

    fireEvent.click(await todayCard());
    await appeared();

    expectPicture(standIn() as HTMLElement, 256 / 0.9, (256 / 0.9) * (4 / 3));
    await advance(popMilliseconds);
    expectPicture(standIn() as HTMLElement, 768 * 0.75, 768);
  });

  it('hides the thumbnail while its story is open', async () => {
    renderApp('/');
    const card = await todayCard();

    fireEvent.click(card);
    await opened();

    expect(thumbnailOf(card)).not.toBeVisible();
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

  it('pops from a recent day the same way', async () => {
    renderApp('/');
    const link = await yesterday();

    fireEvent.click(link);
    await opened();

    expect(growth()).toHaveAttribute('data-entrance', 'pop');
    expect(close()).not.toBeVisible();
    expect(thumbnailOf(link)).not.toBeVisible();
  });

  it('presses in while a touch holds it, and pops on release', async () => {
    renderApp('/');
    const link = await yesterday();
    const touch = user();

    await touch.pointer({ keys: '[TouchA>]', target: link });
    expect(thumbnailOf(link)).toHaveClass(pressedIn);

    await touch.pointer({ keys: '[/TouchA]', target: link });
    expect(thumbnailOf(link)).not.toHaveClass(pressedIn);
    await opened();
    expect(growth()).toHaveAttribute('data-entrance', 'pop');
  });

  it('stays as it is under a second finger', async () => {
    renderApp('/');
    const link = await yesterday();
    const second = secondFinger({ clientX: 0, clientY: 0 });
    fireEvent.pointerDown(document.body, { pointerId: 1, isPrimary: true, pointerType: 'touch' });

    second.down(link);

    expect(thumbnailOf(link)).not.toHaveClass(pressedIn);
    await second.lift(link);
    fireEvent.pointerUp(document.body, { pointerId: 1, isPrimary: true, pointerType: 'touch' });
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

  it('keeps the thumbnail with its ring, showing nothing over the page, until its day arrives', async () => {
    const answer = heldDay('2026-11-10', [onDay('2026-11-10', 2024)]);
    renderApp('/');
    const link = await yesterday();

    fireEvent.click(link);
    await advance(1000);

    expect(link).toHaveAttribute('aria-busy', 'true');
    expect(thumbnailOf(link)).toBeVisible();
    expect(
      screen.getByRole('link', { name: 'On This Day, 11 Nov, not seen yet', hidden: true }),
    ).toHaveAttribute('aria-busy', 'false');
    expect(within(story()).queryByRole('button', { name: 'Close' })).toBeNull();
    answer.release();
    await opened();
    expect(link).toHaveAttribute('aria-busy', 'false');
    expect(growth()).toHaveAttribute('data-entrance', 'pop');
  });

  it('never pops a day that fails, and fades in when Try again brings it', async () => {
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
    expect(thumbnailOf(link)).toBeVisible();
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

  it.each([
    ['width', { width: 0 }],
    ['height', { height: 0 }],
  ])('fades in from a thumbnail with no %s', async (_, size) => {
    renderApp('/');
    const link = await yesterday();
    thumbnailBox = { ...tappedBox, ...size };

    fireEvent.click(link);
    await opened();

    expect(growth()).toHaveAttribute('data-entrance', 'fade');
    expect(thumbnailOf(link)).toBeVisible();
  });
});

describe('a story opened without a tap', () => {
  it('fades in with its controls showing and its time running', async () => {
    renderApp('/day/2026-11-11?year=2025');

    await opened();

    expect(growth()).toHaveAttribute('data-entrance', 'fade');
    expect(standIn()).toBeNull();
    expect(close()).toBeVisible();
    await advance(memoryMilliseconds);
    expect(segment(1)).toHaveAttribute('data-state', 'playing');
  });

  it('leaves a thumbnail tapped while it faded out waiting with its ring', async () => {
    renderApp('/day/2026-11-11?year=2025');
    await opened();
    fireEvent.click(close());
    await advance(0);
    const answer = heldDay('2026-11-10', [onDay('2026-11-10', 2024)]);
    const link = await yesterday();

    fireEvent.click(link);
    await advance(fadeOutMilliseconds + frameMilliseconds);

    expect(link).toHaveAttribute('aria-busy', 'true');
    answer.release();
  });

  it('fades out when it closes', async () => {
    renderApp('/day/2026-11-11?year=2025');
    await opened();

    fireEvent.click(close());
    await advance(0);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(shrinking()).toHaveAttribute('data-closing', 'fade');
    expect(shrinking().style.opacity).toBe('1');
    expect(shrinking().style.animationTimingFunction).toBe('cubic-bezier(0.42, 0, 0.58, 1)');
    await advance(fadeOutMilliseconds);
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
    const link = await yesterday();
    fireEvent.click(link);
    await advance(0);

    await act(() =>
      router.navigate({ to: '/day/$date', params: { date: '2026-11-10' }, search: { year: 2023 } }),
    );
    answer.release();
    await opened();

    expect(growth()).toHaveAttribute('data-entrance', 'fade');
    expect(thumbnailOf(link)).toBeVisible();
  });
});

describe.each([
  ['under reduced motion', reduceMotion],
  [
    'with the Opening off',
    () => {
      server.use(refreshSucceeds(sessionWith({ storyOpeningEnabled: false })));
    },
  ],
])('%s', (_, turnOff) => {
  it('fades a tapped story in and out, never hiding its thumbnail', async () => {
    turnOff();
    renderApp('/');
    const card = await todayCard();

    fireEvent.click(card);
    await opened();

    expect(growth()).toHaveAttribute('data-entrance', 'fade');
    expect(standIn()).toBeNull();
    expect(close()).toBeVisible();
    expect(thumbnailOf(card)).toBeVisible();
    fireEvent.click(close());
    await advance(0);
    expect(shrinking()).toHaveAttribute('data-closing', 'fade');
    expectBox(fadingCard(), fullScreen);
    expect(fadingCard().style.borderRadius).toBe('0px');
    expect(dimmed()).toBe(1);
    await advance(fadeOutMilliseconds + frameMilliseconds);
    expect(closing()).toBeNull();
    expect(thumbnailOf(await todayCard())).not.toHaveAttribute('data-landing');
  });
});

describe('a story pulled down that only fades', () => {
  const share = 400 / 768;

  it('vanishes from where it was let go with the Opening off, the page as dimmed as it was', async () => {
    server.use(refreshSucceeds(sessionWith({ storyOpeningEnabled: false })));
    renderApp('/');
    await tapped(todayCard());
    await drag(0, 400, middle(), 500);
    storyBox = pulledBox;

    await letGo();

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(shrinking()).toHaveAttribute('data-closing', 'fade');
    expectBox(fadingCard(), pulledBox);
    expect(fadingCard().style.borderRadius).toBe('24px');
    expect(fadingCard().querySelector('img')).toHaveAttribute('src', preview(id('2026-11-11')));
    expect(dimmed()).toBeCloseTo(1 - share, 5);
  });

  it('cuts to Home under reduced motion', async () => {
    reduceMotion();
    const { router } = renderApp('/');
    const card = await todayCard();
    await tapped(Promise.resolve(card));
    await drag(0, 400, middle(), 500);

    await letGo();

    expect(router.state.location.href).toBe('/');
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(closing()).toBeNull();
    expect(thumbnailOf(card)).toBeVisible();
  });

  it('still fades from its Close button under reduced motion, right after a pull too short to close', async () => {
    reduceMotion();
    renderApp('/');
    await tapped(todayCard());
    await drag(0, 100, middle(), 500);
    await letGo(100);
    expect(story()).toBeVisible();

    fireEvent.click(close());
    await advance(0);

    expect(shrinking()).toHaveAttribute('data-closing', 'fade');
    expect(dimmed()).toBe(1);
  });
});

describe("the browser's bars around a story", () => {
  const black = 'all: rgb(0, 0, 0)';
  const player = document.createElement('style');
  player.textContent = '.bg-player { background-color: #000; }';

  beforeEach(() => {
    document.head.append(player);
    return () => {
      player.remove();
    };
  });

  it('are black while it is open, and take the theme again once it closes', async () => {
    renderApp('/');
    await tapped(todayCard());
    expect(themeColourTags()).toEqual([black, ...perSchemeThemeColourTags()]);

    fireEvent.click(close());
    await advance(0);

    expect(themeColourTags()).toEqual(perSchemeThemeColourTags());
  });

  it('stay black when another tab chooses a theme, which shows once it closes', async () => {
    renderApp('/');
    await tapped(todayCard());
    const themed = [`any scheme: ${surfaceColour('dark')}`, ...perSchemeThemeColourTags()];

    localStorage.setItem('anichron.theme', 'dark');
    fireEvent(window, new StorageEvent('storage', { key: 'anichron.theme' }));

    expect(themeColourTags()).toEqual([black, ...themed]);
    fireEvent.click(close());
    await advance(0);
    expect(themeColourTags()).toEqual(themed);
  });

  it('are black over a day that failed to load', async () => {
    days['2026-11-11'] = () => problemResponse(503, 'service_unavailable');
    renderApp('/day/2026-11-11?year=2025');
    await screen.findByRole('dialog');
    await advance(10_000);

    expect(within(story()).getByRole('button', { name: 'Try again' })).toBeVisible();
    expect(themeColourTags()).toEqual([black, ...perSchemeThemeColourTags()]);
  });
});

describe('a tapped story closing', () => {
  const pressedThumbnail = {
    x: 16 + 256 * 0.03,
    y: 100 + 192 * 0.03,
    width: 256 * 0.94,
    height: 192 * 0.94,
  };

  it('shrinks its frame from the full screen to 0.94 of the thumbnail, its picture to the crop', async () => {
    renderApp('/');
    await tapped(todayCard());

    fireEvent.click(close());
    await advance(0);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(shrinking()).toHaveAttribute('data-closing', 'pop');
    expect(shrinkingFrame().querySelector('img')).toHaveAttribute('src', preview(id('2026-11-11')));
    expectBox(shrinkingFrame(), fullScreen);
    expectPicture(shrinkingFrame(), 1024, 768);
    expect(shrinkingFrame().style.animationTimingFunction).toBe(quintOut);
    await advance(closeMilliseconds - 1);
    expectBox(shrinkingFrame(), fullScreen);
    await advance(1);
    expectBox(shrinkingFrame(), pressedThumbnail);
    expectPicture(shrinkingFrame(), (256 * 0.94) / 0.9, (192 * 0.94) / 0.9);
    expect(shrinkingFrame().style.opacity).toBe('');
    await advance(frameMilliseconds);
    expect(closing()).toBeNull();
  });

  it('keeps the thumbnail hidden until the frame lands, then shows it springing back', async () => {
    renderApp('/');
    const card = await todayCard();
    await tapped(Promise.resolve(card));

    fireEvent.click(close());
    await advance(closeMilliseconds);

    expect(thumbnailOf(card)).not.toBeVisible();
    expect(thumbnailOf(card)).not.toHaveAttribute('data-landing');
    await advance(frameMilliseconds);
    expect(thumbnailOf(card)).toBeVisible();
    expect(thumbnailOf(card)).toHaveAttribute('data-landing', 'true');
  });

  it('springs only the thumbnail it landed on, until the next tap', async () => {
    renderApp('/');
    const card = await todayCard();
    await tapped(Promise.resolve(card));
    fireEvent.click(close());
    await advance(closeMilliseconds + frameMilliseconds);
    const link = await yesterday();

    expect(thumbnailOf(link)).not.toHaveAttribute('data-landing');
    fireEvent.click(link);
    await opened();
    expect(thumbnailOf(card)).not.toHaveAttribute('data-landing');
  });

  it('springs no more once the page left home', async () => {
    const { router } = renderApp('/');
    await tapped(todayCard());
    fireEvent.click(close());
    await advance(closeMilliseconds + frameMilliseconds);

    await act(() => router.navigate({ to: '/settings' }));
    await act(() => router.navigate({ to: '/' }));

    expect(thumbnailOf(await todayCard())).not.toHaveAttribute('data-landing');
  });

  it('crops the picture it lands with by its own shape, not the thumbnail picture', async () => {
    days['2026-11-11'] = [
      yearGroup(
        2025,
        memory(id('2026-11-11'), 2025, { width: 3000, height: 4000 }),
        memory(id('2026-11-11', 1), 2025),
      ),
    ];
    renderApp('/');
    await tapped(todayCard());

    fireEvent.click(close());
    await advance(0);

    expectPicture(shrinkingFrame(), 768 * 0.75, 768);
    await advance(closeMilliseconds);
    expectPicture(shrinkingFrame(), (256 * 0.94) / 0.9, ((256 * 0.94) / 0.9) * (4 / 3));
  });

  it('crops by the frame it leaves from when its memory has no size', async () => {
    days['2026-11-11'] = [
      yearGroup(
        2025,
        memory(id('2026-11-11'), 2025, { width: null, height: null }),
        memory(id('2026-11-11', 1), 2025),
      ),
    ];
    renderApp('/');
    await tapped(todayCard());

    fireEvent.click(close());
    await advance(0);

    expectPicture(shrinkingFrame(), 1024, 768);
  });

  it('fades when its thumbnail is no longer on the page', async () => {
    const { router } = renderApp('/');
    await tapped(todayCard());
    days['2026-11-11'] = [onDay('2026-11-11', 2025, 6)];

    await act(() =>
      router.options.context.queryClient.refetchQueries({ queryKey: dayKey('2026-11-11') }),
    );
    await advance(1000);
    const card = screen.getByRole('link', { name: /^On This Day/, hidden: true });
    expect(card.querySelector('img')).toHaveAttribute(
      'src',
      proxyUrl(id('2026-11-11', 6), 'thumbnail'),
    );
    fireEvent.click(close());
    await advance(0);

    expect(shrinking()).toHaveAttribute('data-closing', 'fade');
  });

  it('still shrinks after its address changed while it played', async () => {
    const { router } = renderApp('/');
    await tapped(todayCard());

    await act(() =>
      router.navigate({ to: '/day/$date', params: { date: '2026-11-11' }, search: { year: 2024 } }),
    );
    fireEvent.click(close());
    await advance(0);

    expectBox(shrinkingFrame(), fullScreen);
  });

  it('shrinks the same way on Back', async () => {
    const { router } = renderApp('/');
    await tapped(todayCard());

    act(() => {
      router.history.back();
    });
    await advance(0);

    expectBox(shrinkingFrame(), fullScreen);
    await advance(closeMilliseconds);
    expectBox(shrinkingFrame(), pressedThumbnail);
  });

  it('starts from where a pull let go, the story staying there until it leaves', async () => {
    const { router } = renderApp('/', { history: browserHistoryAt('/') });
    await tapped(todayCard());
    const leave = vi.spyOn(router.history, 'go').mockImplementation(() => undefined);
    await drag(0, 400, middle(), 500);
    storyBox = pulledBox;
    const card = story().querySelector('[data-viewer]') as HTMLElement;
    const pulled = card.style.transform;

    await letGo();
    await advance(1000);

    expect(pulled).toContain('translateY(400px)');
    expect(card.style.transform).toBe(pulled);
    leave.mockRestore();
    router.history.back();
    await left();
    expect(screen.queryByRole('dialog')).toBeNull();
    expectBox(shrinkingFrame(), pulledBox);
    expectPicture(shrinkingFrame(), 512, 384);
  });

  it('stays where it was let go when the pull caught it springing back', async () => {
    const { router } = renderApp('/', { history: browserHistoryAt('/') });
    await tapped(todayCard());
    vi.spyOn(router.history, 'go').mockImplementation(() => undefined);
    await drag(0, 100, middle(), 500);
    await letGo(100);
    await drag(0, 400, middle());
    const card = story().querySelector('[data-viewer]') as HTMLElement;

    await letGo();
    await advance(1000);

    expect(card.style.transform).toContain('translateY(400px)');
  });

  it('forgets a pull that sprang back', async () => {
    renderApp('/');
    await tapped(todayCard());
    storyBox = pulledBox;
    await swipe(0, 100, middle(), 500);
    storyBox = fullScreen;

    fireEvent.click(close());
    await advance(0);

    expectBox(shrinkingFrame(), fullScreen);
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

    expect(shrinkingFrame().querySelector('img')).toHaveAttribute(
      'src',
      preview(id('2026-11-11', 1)),
    );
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

    expect(shrinkingFrame().querySelector('img')).toBeNull();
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

  it('stops shrinking when another thumbnail is tapped, showing its own thumbnail again', async () => {
    renderApp('/');
    const card = await todayCard();
    await tapped(Promise.resolve(card));
    fireEvent.click(close());
    await advance(0);

    fireEvent.click(await yesterday());

    expect(closing()).toBeNull();
    expect(thumbnailOf(card)).toBeVisible();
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
