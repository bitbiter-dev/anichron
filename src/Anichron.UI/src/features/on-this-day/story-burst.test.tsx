import { cleanup, fireEvent, screen, within, waitFor } from '@testing-library/react';
import { encode } from 'blurhash';
import { HttpResponse } from 'msw';
import { act } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { paintsBlurhashes } from '../../test/canvas';
import { interactionAnswers, type Interacted } from '../../test/handlers/assets';
import { problemResponse, refreshSucceeds } from '../../test/handlers/auth';
import { hold, memory, yearGroup } from '../../test/handlers/flashbacks';
import { burstAnswers } from '../../test/handlers/bursts';
import { sessionWith } from '../../test/handlers/profile';
import { holdProxy, proxyAnswers, stalledProxy } from '../../test/handlers/proxies';
import { laysOut } from '../../test/layout';
import { settleMotionFrames } from '../../test/motion';
import { secondFinger } from '../../test/second-finger';
import { rendersBetweenListeners } from '../../test/listeners';
import { renderApp } from '../../test/render-app';
import { server } from '../../test/server';
import {
  browserBack,
  browserForward,
  browserHistoryAt,
  browserTraversal,
} from '../../test/browser-history';
import { advance, user } from '../../test/time';
import { toastsLeft } from '../../test/toasts';
import {
  ids,
  preview,
  storyName,
  flashback,
  landingName,
  todayCard,
  story,
  button,
  fromMemory,
  showing,
  drag,
  swipe,
  failure,
  middle,
  onScreen,
  segment,
  circle,
  shown,
  openLanding,
  phone,
  compact,
  withCompact,
  openStory,
  serveThreeYears,
  toast,
} from '../../test/story';

beforeEach(serveThreeYears);

describe('a burst', () => {
  const burstId = '0199a1b2-c3d4-7e5f-8a9b-0000000e2025';
  const frameIds = [
    ids.a2025,
    '0199a1b2-c3d4-7e5f-8a9b-0000000f2025',
    '0199a1b2-c3d4-7e5f-8a9b-0000000c2025',
  ];
  const frame = (id: string, index: number) =>
    memory(id, 2025, { burst: { burstId, isCover: index === 0, count: frameIds.length } });
  let opened: string[];
  let sent: Interacted[];
  let refuse: boolean;

  beforeEach(() => {
    opened = [];
    sent = [];
    refuse = false;
    flashback.years = [
      yearGroup(2025, frame(ids.a2025, 0), memory(ids.b2025, 2025)),
      yearGroup(2023, memory(ids.a2023, 2023)),
    ];
    server.use(
      refreshSucceeds(sessionWith({ storyReactionsEnabled: false })),
      burstAnswers((id) => {
        opened.push(id);
        const hidden = sent.filter(({ body }) => (body as { hidden?: boolean }).hidden);
        return frameIds.map(frame).filter((shown) => !hidden.some(({ id }) => id === shown.id));
      }),
      interactionAnswers(sent, () => (refuse ? problemResponse(500, 'unknown') : undefined)),
    );
  });

  const details = () => screen.getByRole('dialog', { name: 'Burst frames' });
  const counter = () => within(details()).getByText(/^\d+ \/ \d+$/);
  const frameShown = () =>
    within(details())
      .getAllByRole('img')
      .map((img) => img.getAttribute('aria-label'));

  const badge = (count: number) => button(`Open burst, ${String(count)} frames`);

  async function openDetails() {
    await user().click(badge(3));
    await advance(0);
    return await screen.findByRole('img', { name: 'Frame 1 of 3' });
  }

  const frameSources = () =>
    [...details().querySelectorAll('img')].map((image) => image.getAttribute('src'));

  const side = (step: 'previous' | 'next') =>
    details().querySelector<HTMLElement>(`[data-neighbour="${step}"]`);

  async function sidesShown() {
    await framesArrived();
    const idsIn = (box: HTMLElement) =>
      [...box.querySelectorAll('img')].map((image) =>
        frameIds.find((id) => fromMemory(image.getAttribute('src')) === preview(id)),
      );
    return Object.fromEntries(
      (['previous', 'next'] as const).flatMap((step) => {
        const box = side(step);
        return box ? [[step, idsIn(box)]] : [];
      }),
    );
  }

  async function framesArrived() {
    await waitFor(() => {
      expect(frameSources()).toHaveLength(details().querySelectorAll('[role="img"]').length);
    });
    return frameSources().map(fromMemory);
  }

  it('pauses while held, plays on when released, and pauses from the pause button', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    const pointer = user();

    await pointer.pointer({ keys: '[MouseLeft>]', target: middle() });
    await advance(30_000);
    expect(showing()).toBe(preview(ids.a2025));
    expect(segment(0).style.animationPlayState).toBe('paused');
    await pointer.pointer({ keys: '[/MouseLeft]', target: middle() });
    expect(segment(0).style.animationPlayState).toBe('running');

    await user().click(button('Pause'));
    expect(segment(0).style.animationPlayState).toBe('paused');
    await advance(30_000);
    expect(showing()).toBe(preview(ids.a2025));
    expect(button('Play')).toBeVisible();
  });

  it('opens its frames from its badge, with the story paused', async () => {
    const { container } = await openStory('/day/2026-11-11?year=2025');
    await shown();
    await advance(1000);

    await openDetails();

    expect(opened).toEqual([burstId]);
    expect(counter()).toHaveTextContent('1 / 3');
    expect(frameShown()).toEqual(['Frame 1 of 3']);
    expect(await framesArrived()).toEqual(frameIds.map(preview));
    expect(await axeResults(container)).toHaveNoViolations();
    await advance(30_000);
    expect(details()).toBeVisible();
    expect(document.querySelector('ol > li > span')).toHaveStyle({
      animationPlayState: 'paused',
    });
  });

  it('moves to the next memory on a middle tap, opening nothing', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();

    await user().click(middle());

    expect(showing()).toBe(preview(ids.b2025));
    expect(circle()).toBeNull();
    expect(button('Pause')).toBeVisible();
    expect(screen.queryByRole('dialog', { name: 'Burst frames' })).toBeNull();
    expect(opened).toEqual([]);
  });

  it('pauses while held', async () => {
    const pointer = user();
    await openStory('/day/2026-11-11?year=2025');
    await shown();

    await pointer.pointer({ keys: '[MouseLeft>]', target: middle() });
    await advance(30_000);
    await pointer.pointer({ keys: '[/MouseLeft]', target: middle() });

    expect(showing()).toBe(preview(ids.a2025));
  });

  it('pauses from the pause button', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();

    await user().click(button('Pause'));
    await advance(30_000);

    expect(showing()).toBe(preview(ids.a2025));
  });

  it('plays on once its frames close after one was starred', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await openDetails();

    await user().click(detailsButton('Star'));
    await user().click(detailsButton('Close'));
    await advance(0);

    expect(button('Pause')).toBeVisible();
    expect(segment(0)).toHaveStyle({ animationPlayState: 'running' });
  });

  it('shows its badge under the title, its icon, Burst with its frame count and a chevron, and no button at the bottom', async () => {
    const { container } = await openStory('/day/2026-11-11?year=2025');
    await shown();

    const top = screen.getByRole('status').closest('.pointer-events-none') as HTMLElement;
    expect(within(top).getByRole('button', { name: 'Open burst, 3 frames' })).toHaveTextContent(
      /^Burst \(3\)$/,
    );
    expect(
      [...badge(3).querySelectorAll('svg')].map((icon) => [
        icon.getAttribute('aria-hidden'),
        icon
          .getAttribute('class')
          ?.split(' ')
          .find((name) => name.startsWith('lucide-')),
      ]),
    ).toEqual([
      ['true', 'lucide-layers'],
      ['true', 'lucide-chevron-right'],
    ]);
    expect(within(story()).getAllByRole('button', { name: /burst/ })).toHaveLength(1);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  const returnButton = () => within(details()).getByRole('button', { name: 'Return to story' });
  const actionsPill = () =>
    within(details()).getByRole('button', { name: 'Star' }).parentElement as HTMLElement;
  const dots = () => within(details()).getByTestId('burst-dots');
  const frameTrack = () =>
    within(details()).getByRole('button', { name: 'Previous' }).parentElement
      ?.previousElementSibling as HTMLElement;
  const dotMarks: Record<string, string> = { full: '', 'three-quarters': '¾', half: '½' };
  const dotsNumber = (name: string) =>
    Number((dots().firstElementChild as HTMLElement).style.getPropertyValue(name));
  const dotsShown = () =>
    [...dots().querySelectorAll<HTMLElement>('[data-frame]')]
      .filter(({ dataset }) => dataset.size !== 'none')
      .map(
        ({ dataset }) =>
          `${String(dataset.frame)}${String(dotMarks[String(dataset.size)])}${Number(dataset.frame) === dotsNumber('--start') + dotsNumber('--lit') ? '*' : ''}`,
      )
      .join(' ');

  it('shows its own round return button beside the actions, which closes the frames', async () => {
    const { container } = await opened3();

    expect(returnButton()).toBeVisible();
    expect(actionsPill()).not.toContainElement(returnButton());
    expect(
      within(actionsPill())
        .getAllByRole('button')
        .map((action) => action.getAttribute('aria-label')),
    ).toEqual(['Star', 'Like', 'Hide']);
    expect(await axeResults(container)).toHaveNoViolations();

    await user().click(returnButton());
    await advance(0);

    expect(screen.queryByRole('dialog', { name: 'Burst frames' })).toBeNull();
    expect(story()).toBeVisible();
  });

  it('keeps its dots in place outside the moving frame, lighting the frame shown', async () => {
    await opened3();
    const shownDots = dots();
    expect(frameTrack()).toContainElement(screen.getByRole('img', { name: 'Frame 1 of 3' }));
    expect(frameTrack()).not.toContainElement(shownDots);
    expect(dotsShown()).toBe('0* 1 2');
    expect(dotsNumber('--shown')).toBe(3);

    await user().click(detailsButton('Next'));
    expect(dots()).toBe(shownDots);
    expect(dotsShown()).toBe('0 1* 2');

    await swipe(-300, 0, frames());
    expect(dotsShown()).toBe('0 1 2*');

    await swipe(40, 0, frames());
    expect(counter()).toHaveTextContent('3 / 3');
    expect(dotsShown()).toBe('0 1 2*');

    await user().click(detailsButton('Previous'));
    expect(dotsShown()).toBe('0 1* 2');
  });

  it('keeps its controls and its place through a hold', async () => {
    await opened3();
    const pointer = user();

    await pointer.pointer({ keys: '[MouseLeft>]', target: detailsButton('Next') });
    await advance(1000);
    expect(dots()).toBeVisible();
    expect(detailsButton('Close')).toBeVisible();

    await pointer.pointer({ keys: '[/MouseLeft]', target: detailsButton('Next') });
    await advance(100);
    expect(counter()).toHaveTextContent('1 / 3');
    expect(dots()).toBeVisible();
    expect(detailsButton('Close')).toBeVisible();
  });

  describe('its history entry', () => {
    const storyPath = '/day/2026-11-11?year=2025';
    const framesPath = `/day/2026-11-11?year=2025&burst=${burstId}`;
    const place = () => `${location.pathname}${location.search}`;
    const framesShut = () => screen.queryByRole('dialog', { name: 'Burst frames' }) === null;

    async function storyOverHome(path = storyPath) {
      const history = browserHistoryAt('/');
      history.push(path);
      history.flush();
      const length = window.history.length;
      renderApp(path, { history });
      await screen.findByRole('dialog', { name: storyName });
      await shown();
      return length;
    }

    it('returns to the story on a back from its frames, playing on the burst, and a second back leaves the story', async () => {
      await storyOverHome();
      await advance(1000);

      await openDetails();
      expect(place()).toBe(framesPath);

      await browserBack();
      expect(framesShut()).toBe(true);
      expect(place()).toBe(storyPath);
      expect(showing()).toBe(preview(ids.a2025));
      expect(segment(0)).toHaveStyle({ animationPlayState: 'running' });

      await browserBack();
      await waitFor(() => {
        expect(screen.queryByRole('dialog', { name: storyName })).toBeNull();
      });
      expect(place()).toBe('/');
    });

    async function leftForHome() {
      await browserBack();
      await waitFor(() => {
        expect(screen.queryByRole('dialog', { name: storyName })).toBeNull();
      });
      expect(place()).toBe('/');
    }

    it.each([
      ['its return button', () => user().click(returnButton())],
      ['its close button', () => user().click(detailsButton('Close'))],
      ['Escape', () => user().keyboard('{Escape}')],
    ])('goes back to the story with %s, as a browser back does', async (_, close) => {
      await storyOverHome();
      const length = window.history.length;
      await openDetails();

      await close();
      await browserTraversal();

      expect(framesShut()).toBe(true);
      expect(place()).toBe(storyPath);
      expect(window.history.length).toBe(length + 1);
      await leftForHome();
    });

    it('leaves the story with one back after opening and closing its frames twice', async () => {
      await storyOverHome();

      for (let time = 0; time < 2; time++) {
        await openDetails();
        await user().click(returnButton());
        await browserTraversal();
      }

      expect(place()).toBe(storyPath);
      await leftForHome();
    });

    it('goes back once when closed twice before the first close lands', async () => {
      await storyOverHome();
      await openDetails();
      const go = vi.spyOn(window.history, 'go');

      fireEvent.click(returnButton());
      fireEvent.click(returnButton());
      await browserTraversal();

      expect(go).toHaveBeenCalledExactlyOnceWith(-1);
      expect(framesShut()).toBe(true);
      expect(story()).toBeVisible();
      expect(place()).toBe(storyPath);
    });

    it('lands on the story with its frames closed when started in them', async () => {
      const length = await storyOverHome(framesPath);
      await advance(0);

      expect(framesShut()).toBe(true);
      expect(place()).toBe(storyPath);
      expect(window.history.length).toBe(length);
      expect(showing()).toBe(preview(ids.a2025));
      expect(segment(0)).toHaveStyle({ animationPlayState: 'running' });
    });

    it('lands on the story with its frames closed on a back into them, keeping the way forward', async () => {
      const history = browserHistoryAt('/');
      history.push(framesPath);
      history.flush();
      history.push('/settings');
      renderApp('/settings', { history });
      await screen.findByRole('heading', { name: 'Settings' });

      await browserBack();
      await screen.findByRole('dialog', { name: storyName });

      expect(framesShut()).toBe(true);
      expect(place()).toBe(storyPath);
      await browserForward();
      expect(place()).toBe('/settings');
    });

    it('opens its frames again on a forward to them', async () => {
      await storyOverHome();
      await openDetails();
      await browserBack();

      await browserForward();

      expect(place()).toBe(framesPath);
      expect(counter()).toHaveTextContent('1 / 3');
    });

    it('drops a forward to its frames once the story has moved on', async () => {
      await storyOverHome();
      await openDetails();
      await browserBack();
      await user().click(button('Next'));
      await shown();
      const length = window.history.length;

      await browserForward();

      expect(framesShut()).toBe(true);
      expect(place()).toBe(storyPath);
      expect(showing()).toBe(preview(ids.b2025));
      expect(window.history.length).toBe(length);
    });

    it('opens its frames in a story opened again after one left on another memory', async () => {
      renderApp('/', { history: browserHistoryAt('/') });
      fireEvent.click(await screen.findByRole('link', { name: landingName }));
      await screen.findByRole('dialog', { name: storyName });
      await shown();
      await user().click(button('Next'));
      await shown();
      fireEvent.click(button('Close'));
      await browserTraversal();
      await waitFor(() => {
        expect(screen.queryByRole('dialog', { name: storyName })).toBeNull();
      });

      fireEvent.click(await screen.findByRole('link', { name: landingName }));
      await screen.findByRole('dialog', { name: storyName });
      await shown();
      await openDetails();
      await browserTraversal();

      expect(place()).toBe(framesPath);
      expect(counter()).toHaveTextContent('1 / 3');
    });

    it('leaves for Home and stays there when the last frame of the day’s last memory is hidden', async () => {
      flashback.years = [yearGroup(2025, frame(ids.a2025, 0))];
      await storyOverHome();
      await openDetails();
      await user().click(detailsButton('Hide'));
      await user().click(detailsButton('Hide'));

      await user().click(detailsButton('Hide'));
      await browserTraversal();

      await waitFor(() => {
        expect(screen.queryByRole('dialog', { name: storyName })).toBeNull();
      });
      expect(place()).toBe('/');
      await advance(1000);
      expect(screen.queryByRole('dialog', { name: storyName })).toBeNull();
      expect(place()).toBe('/');
    });

    it('leaves for Home when its last frame is hidden after its frames were opened and closed before', async () => {
      flashback.years = [yearGroup(2025, frame(ids.a2025, 0))];
      await storyOverHome();
      await openDetails();
      await user().click(returnButton());
      await browserTraversal();
      await openDetails();
      await user().click(detailsButton('Hide'));
      await user().click(detailsButton('Hide'));

      await user().click(detailsButton('Hide'));
      await browserTraversal();

      await waitFor(() => {
        expect(screen.queryByRole('dialog', { name: storyName })).toBeNull();
      });
      expect(place()).toBe('/');
    });

    it('leaves its history alone when a memory that is no burst is hidden', async () => {
      await storyOverHome();
      await user().click(button('Next'));
      await shown();
      const length = window.history.length;

      await user().click(button('Hide'));
      await advance(0);

      expect(showing()).toBe(preview(ids.a2023));
      expect(place()).toBe(storyPath);
      expect(window.history.length).toBe(length);
    });

    it('neither opens its frames nor adds an entry for a badge pressed while the year slides in', async () => {
      flashback.years = [
        yearGroup(2026, memory(ids.a2021, 2026)),
        yearGroup(2025, frame(ids.a2025, 0), memory(ids.b2025, 2025)),
      ];
      await storyOverHome('/day/2026-11-11?year=2026');
      const length = window.history.length;
      await user().click(button('Next'));

      await user().click(badge(3));
      await advance(0);

      expect(framesShut()).toBe(true);
      expect(place()).toBe('/day/2026-11-11?year=2026');
      expect(window.history.length).toBe(length);
    });
  });

  describe('of more frames than its dots show', () => {
    async function openLongBurst(count: number) {
      const longIds = [
        ids.a2025,
        ...Array.from(
          { length: count - 1 },
          (_, index) => `0199a1b2-c3d4-7e5f-8a9b-${String(index + 1).padStart(12, '0')}`,
        ),
      ];
      const longFrame = (id: string, index: number) =>
        memory(id, 2025, { burst: { burstId, isCover: index === 0, count } });
      flashback.years = [
        yearGroup(2025, longFrame(ids.a2025, 0)),
        yearGroup(2023, memory(ids.a2023, 2023)),
      ];
      server.use(burstAnswers(() => longIds.map(longFrame)));
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await user().click(badge(count));
      await screen.findByText(`1 / ${String(count)}`);
    }

    async function step(move: 'Next' | 'Previous', times: number, place: string) {
      for (let done = 0; done < times; done++) await user().click(detailsButton(move));
      expect(counter()).toHaveTextContent(place);
    }

    it('shows a window of nine dots that keeps the lit one in the middle, back to the first frame', async () => {
      await openLongBurst(30);

      expect(dotsShown()).toBe('0* 1 2 3 4 5 6 7¾ 8½');
      expect(dotsNumber('--shown')).toBe(9);
      await step('Next', 1, '2 / 30');
      expect(dotsShown()).toBe('0 1* 2 3 4 5 6 7¾ 8½');
      await step('Next', 3, '5 / 30');
      expect(dotsShown()).toBe('0 1 2 3 4* 5 6 7¾ 8½');
      await step('Next', 1, '6 / 30');
      expect(dotsShown()).toBe('1½ 2¾ 3 4 5* 6 7 8¾ 9½');
      await step('Next', 1, '7 / 30');
      expect(dotsShown()).toBe('2½ 3¾ 4 5 6* 7 8 9¾ 10½');
      await step('Previous', 1, '6 / 30');
      expect(dotsShown()).toBe('1½ 2¾ 3 4 5* 6 7 8¾ 9½');
      await step('Previous', 1, '5 / 30');
      expect(dotsShown()).toBe('0 1 2 3 4* 5 6 7¾ 8½');
      await step('Previous', 1, '4 / 30');
      expect(dotsShown()).toBe('0 1 2 3* 4 5 6 7¾ 8½');
    });

    it('stops its window at the last nine frames, the lit dot moving on to the last', async () => {
      await openLongBurst(11);

      await step('Next', 5, '6 / 11');
      expect(dotsShown()).toBe('1½ 2¾ 3 4 5* 6 7 8¾ 9½');
      await step('Next', 1, '7 / 11');
      expect(dotsShown()).toBe('2½ 3¾ 4 5 6* 7 8 9 10');
      await step('Next', 1, '8 / 11');
      expect(dotsShown()).toBe('2½ 3¾ 4 5 6 7* 8 9 10');
      await step('Next', 3, '11 / 11');
      expect(dotsShown()).toBe('2½ 3¾ 4 5 6 7 8 9 10*');
    });

    it('moves the lit dot, the row under it and the size of its dots in one timing', async () => {
      await openLongBurst(30);

      const lit = within(dots()).getByTestId('burst-lit-dot');
      const row = dots().querySelector('[data-frame]')?.parentElement;
      const dot = dots().querySelector('[data-frame]')?.firstElementChild;
      expect(lit).toHaveClass('transition-[translate]', 'duration-(--duration-base)');
      expect(row).toHaveClass('transition-[translate]', 'duration-(--duration-base)');
      expect(dot).toHaveClass('transition-[scale]', 'duration-(--duration-base)');
    });
  });

  it('shows the compact preview of each frame on a phone that decodes JPEG XL', async () => {
    server.use(burstAnswers(() => frameIds.map((id, index) => withCompact(frame(id, index)))));
    await openStory('/day/2026-11-11?year=2025', phone());
    await shown();

    await openDetails();

    expect(await framesArrived()).toEqual(frameIds.map(compact));
  });

  it('closes on Esc and plays on from where the story paused', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await advance(1000);
    await openDetails();
    await advance(30_000);

    await user().keyboard('{Escape}');
    await advance(0);

    expect(screen.queryByRole('dialog', { name: 'Burst frames' })).toBeNull();
    expect(story()).toBeVisible();
    expect(segment(0)).toHaveStyle({ animationPlayState: 'running' });
    await advance(3999);
    expect(showing()).toBe(preview(ids.a2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  const detailsButton = (name: string) => within(details()).getByRole('button', { name });
  const frames = () => detailsButton('Previous').nextElementSibling as HTMLElement;

  async function opened3() {
    const rendered = await openStory('/day/2026-11-11?year=2025');
    await shown();
    await openDetails();
    return rendered;
  }

  it('opens again on the frame now its cover, once that is loaded', async () => {
    renderApp('/');
    fireEvent.click(await screen.findByRole('link', { name: landingName }));
    await screen.findByRole('dialog', { name: storyName });
    await shown();
    const received: string[] = [];
    const cover = holdProxy(preview(frameIds[1] as string), received);
    server.use(cover.handler);
    await openDetails();
    await user().click(detailsButton('Hide'));
    await user().keyboard('{Escape}');
    await advance(0);
    fireEvent.click(button('Close'));
    await advance(5000);
    expect(screen.queryByRole('dialog', { name: storyName })).toBeNull();
    received.length = 0;

    fireEvent.click(todayCard());
    await waitFor(() => {
      expect(received).toContain(preview(frameIds[1] as string));
    });

    expect(screen.queryByRole('dialog', { name: storyName })).toBeNull();
    cover.release();
    expect(await screen.findByRole('dialog', { name: storyName })).toBeVisible();
  });

  it('moves a frame with the arrow keys and its edges, stopping at either end', async () => {
    await opened3();

    await user().keyboard('{ArrowLeft}');
    expect(counter()).toHaveTextContent('1 / 3');
    await user().keyboard('{ArrowRight}');
    expect(counter()).toHaveTextContent('2 / 3');
    await user().keyboard('{ArrowRight}{ArrowRight}{ArrowRight}');
    expect(counter()).toHaveTextContent('3 / 3');
    await user().click(detailsButton('Previous'));
    expect(counter()).toHaveTextContent('2 / 3');
    await user().click(detailsButton('Next'));
    await user().click(detailsButton('Next'));
    expect(counter()).toHaveTextContent('3 / 3');
  });

  it('follows a swipe to the next frame, one at a time', async () => {
    await opened3();

    await swipe(-300, 0, frames());

    expect(counter()).toHaveTextContent('2 / 3');
    expect(frameShown()).toEqual(['Frame 2 of 3']);
  });

  it('keeps the frames beside the one shown at its sides, and the ones beyond them', async () => {
    await opened3();
    expect(await sidesShown()).toEqual({ next: [frameIds[1], frameIds[2]] });

    await user().click(detailsButton('Next'));
    expect(await sidesShown()).toEqual({ previous: [frameIds[0]], next: [frameIds[2]] });

    await user().click(detailsButton('Next'));
    expect(await sidesShown()).toEqual({ previous: [frameIds[1], frameIds[0]] });

    server.use(refreshSucceeds());
    fireEvent.click(detailsButton('Hide'));
    await advance(516);
    expect(await sidesShown()).toEqual({ previous: [frameIds[0]] });

    await user().click(detailsButton('Previous'));
    expect(await sidesShown()).toEqual({ next: [frameIds[1]] });
  });

  const secondFails = () =>
    proxyAnswers([], (url) =>
      url === preview(frameIds[1] as string) ? new HttpResponse(null, { status: 404 }) : undefined,
    );

  it('keeps the BlurHash of a frame at the side whose download failed', async () => {
    paintsBlurhashes();
    const blurhash = 'LEHV6nWB2yk8pyo0adR*.7kCMdnj';
    server.use(
      burstAnswers(() => frameIds.map((id, index) => ({ ...frame(id, index), blurhash }))),
      secondFails(),
    );
    await opened3();
    const picturesNext = () => (side('next') as HTMLElement).querySelectorAll('[role="img"]');
    await waitFor(() => {
      expect([...picturesNext()].map((box) => box.querySelector('img'))).not.toContain(null);
    });
    const [failed, arrived] = picturesNext();

    expect(failed?.querySelector('img')).toHaveAttribute('src', preview(frameIds[1] as string));
    expect(failed?.querySelector('canvas')).not.toBeNull();
    expect(arrived?.querySelector('canvas')).toBeNull();
  });

  it('says that a frame failed within its picture, clear of the frames beside it', async () => {
    server.use(secondFails());
    await opened3();
    await user().click(detailsButton('Next'));
    const shownFrame = () => screen.getByRole('img', { name: 'Frame 2 of 3' });
    await waitFor(() => {
      expect(shownFrame().querySelector('img')).not.toBeNull();
    });
    fireEvent.error(shownFrame().querySelector('img') as HTMLImageElement);
    await advance(0);
    fireEvent.error(shownFrame().querySelector('img') as HTMLImageElement);
    await advance(0);

    expect(shownFrame().parentElement).toContainElement(within(details()).getByText(failure));
  });

  it("gives a frame at the side its picture's shape, and none without its size", async () => {
    server.use(
      burstAnswers(() => [
        frame(frameIds[0] as string, 0),
        { ...frame(frameIds[1] as string, 1), width: 3000, height: 4000 },
        { ...frame(frameIds[2] as string, 2), width: null, height: 4000 },
      ]),
    );
    await opened3();
    const next = side('next') as HTMLElement;

    expect(next.style.aspectRatio).toBe('0.75 / 1');
    expect((next.lastElementChild as HTMLElement).style.aspectRatio).toBe('');
  });

  it.each([
    ['next', -200, { left: 900, width: 700 }, 'translateX(550px)'],
    ['previous', 200, { left: -300, width: 400 }, 'translateX(-400px)'],
  ])(
    'settles a swipe to the %s frame from where that frame stood',
    async (step, x, place, transform) => {
      await opened3();
      await user().click(detailsButton('Next'));
      laysOut(1000, { [step]: place });

      await drag(x, 0, frames());
      fireEvent.pointerUp(frames(), {
        clientX: 200 + x,
        clientY: 300,
        pointerId: 1,
        isPrimary: true,
      });
      await advance(16);

      expect(frameTrack().style.transform).toBe(transform);
      await advance(2000);
      expect(frameTrack().style.transform).toBe('none');
    },
  );

  it.each([
    ['lifted', 'pointerup', fireEvent.pointerUp],
    ['been cancelled', 'pointercancel', fireEvent.pointerCancel],
  ])(
    'takes the next touch once the first finger has %s, while a second rests',
    async (_, type, end) => {
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      rendersBetweenListeners(type);
      await openDetails();
      const first = { pointerId: 1, isPrimary: true, button: 0, pointerType: 'touch' };
      const resting = { clientX: 700, clientY: 300 };

      fireEvent.pointerDown(frames(), first);
      await advance(600);
      secondFinger(resting).down(detailsButton('Next'));
      end(frames(), first);
      await advance(100);
      await secondFinger(resting, 3).tap(detailsButton('Next'));

      expect(counter()).toHaveTextContent('2 / 3');
    },
  );

  it('lets go of a drag whose frames are gone before it ends', async () => {
    await opened3();
    await drag(-200, 0, frames());

    fireEvent.pointerUp(frames(), { pointerId: 1, isPrimary: true });
    cleanup();
    const rethrown = vi.spyOn(globalThis, 'queueMicrotask').mockImplementation(() => undefined);
    settleMotionFrames();

    expect(rethrown).not.toHaveBeenCalled();
  });

  it('never moves on by itself', async () => {
    await opened3();

    await advance(60_000);

    expect(counter()).toHaveTextContent('1 / 3');
  });

  it('leaves the story where it was while the frames are open', async () => {
    await opened3();

    await user().keyboard('{Shift>}{ArrowRight}{/Shift}{ArrowRight} m');
    await user().keyboard('{Escape}');
    await advance(0);

    expect(showing()).toBe(preview(ids.a2025));
    expect(button('Pause')).toBeVisible();
    await advance(5000);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('stays paused once closed when the story was paused before', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(button('Pause'));
    await openDetails();

    await user().click(detailsButton('Close'));
    await advance(0);

    expect(screen.queryByRole('dialog', { name: 'Burst frames' })).toBeNull();
    expect(button('Play')).toBeVisible();
    await advance(10_000);
    expect(showing()).toBe(preview(ids.a2025));
  });

  it('closes on a swipe down, back to the story', async () => {
    await opened3();

    await swipe(0, 300, frames());

    expect(screen.queryByRole('dialog', { name: 'Burst frames' })).toBeNull();
    expect(showing()).toBe(preview(ids.a2025));
    await advance(5000);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('ignores a second finger while the first drags a frame', async () => {
    await opened3();
    const release = await drag(-30, 0, frames());

    await secondFinger({ clientX: 700, clientY: 300 }).tap(detailsButton('Next'));
    await release();

    expect(counter()).toHaveTextContent('1 / 3');
  });

  it('neither closes nor moves a frame on a short swipe down', async () => {
    await opened3();
    await user().keyboard('{ArrowRight}');

    await swipe(0, 100, frames(), 500);

    expect(counter()).toHaveTextContent('2 / 3');
    await user().click(detailsButton('Next'));
    expect(counter()).toHaveTextContent('3 / 3');
  });

  it('moves on from Enter, opening its frames only from its badge', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    act(() => {
      story().focus();
    });

    await user().keyboard('{Enter}');
    expect(showing()).toBe(preview(ids.b2025));
    expect(screen.queryByRole('dialog', { name: 'Burst frames' })).toBeNull();
    await user().click(button('Previous'));
    act(() => {
      badge(3).focus();
    });
    await user().keyboard('{Enter}');

    expect(await screen.findByRole('dialog', { name: 'Burst frames' })).toBeVisible();
  });

  it('moves on from a photo on Enter', async () => {
    flashback.years = [yearGroup(2025, memory(ids.a2025, 2025), memory(ids.b2025, 2025))];
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    act(() => {
      story().focus();
    });

    await user().keyboard('{Enter}');

    expect(showing()).toBe(preview(ids.b2025));
  });

  describe('its frames', () => {
    it.each([
      ['Star', 'starred'],
      ['Like', 'liked'],
    ])('%s each frame on its own', async (name, flag) => {
      await opened3();
      await user().keyboard('{ArrowRight}');

      await user().click(detailsButton(name));
      await advance(0);

      expect(detailsButton(name)).toHaveAttribute('aria-pressed', 'true');
      await user().keyboard('{ArrowLeft}');
      expect(detailsButton(name)).toHaveAttribute('aria-pressed', 'false');
      expect(sent).toEqual([{ id: frameIds[1], body: { [flag]: true } }]);
    });

    it('takes a frame out only once Hide played, and a second press does nothing', async () => {
      server.use(refreshSucceeds());
      await opened3();
      await user().keyboard('{ArrowRight}');

      fireEvent.click(detailsButton('Hide'));
      await advance(250);
      fireEvent.click(detailsButton('Hide'));
      await advance(250);
      expect(frameShown()).toEqual(['Frame 2 of 3']);
      expect(screen.queryByRole('alertdialog')).toBeNull();
      await advance(16);

      expect(frameShown()).toEqual(['Frame 2 of 2']);
      expect(toast()).toHaveTextContent('Memory hidden');
      await waitFor(() => {
        expect(sent).toEqual([{ id: frameIds[1], body: { hidden: true } }]);
      });
    });

    it('leaves the burst with its last frame only once Hide played', async () => {
      server.use(refreshSucceeds());
      await opened3();
      for (let hidden = 1; hidden < frameIds.length; hidden++) {
        fireEvent.click(detailsButton('Hide'));
        await advance(516);
      }

      fireEvent.click(detailsButton('Hide'));
      await advance(500);
      expect(details()).toBeVisible();
      await advance(16);

      expect(screen.queryByRole('dialog', { name: 'Burst frames' })).toBeNull();
      expect(showing()).toBe(preview(ids.b2025));
    });

    it('takes a hidden frame out at once, and Undo puts it back', async () => {
      const { container } = await opened3();
      await user().keyboard('{ArrowRight}');

      await user().click(detailsButton('Hide'));

      expect(frameShown()).toEqual(['Frame 2 of 2']);
      expect(counter()).toHaveTextContent('2 / 2');
      expect((await framesArrived())[0]).toBe(preview(frameIds[2] as string));
      expect(toast()).toHaveTextContent('Memory hidden');
      expect(await axeResults(container)).toHaveNoViolations();
      await user().click(within(toast()).getByRole('button', { name: 'Undo' }));
      await advance(0);

      expect(frameShown()).toEqual(['Frame 2 of 3']);
      expect((await framesArrived())[0]).toBe(preview(frameIds[1] as string));
      expect(sent).toEqual([
        { id: frameIds[1], body: { hidden: true } },
        { id: frameIds[1], body: { hidden: false } },
      ]);
    });

    it('offers Undo for the last of two hidden frames only', async () => {
      await opened3();
      await user().click(detailsButton('Hide'));
      await user().click(detailsButton('Hide'));
      await toastsLeft();

      await user().click(within(toast()).getByRole('button', { name: 'Undo' }));
      await advance(0);

      expect(frameShown()).toEqual(['Frame 1 of 2']);
      expect((await framesArrived())[0]).toBe(preview(frameIds[1] as string));
      expect(sent.at(-1)).toEqual({ id: frameIds[1], body: { hidden: false } });
    });

    it('puts a frame back whose hide could not be saved', async () => {
      await opened3();
      refuse = true;

      await user().click(detailsButton('Hide'));
      await advance(0);

      expect(frameShown()).toEqual(['Frame 1 of 3']);
      expect(counter()).toHaveTextContent('1 / 3');
      await toastsLeft();
      expect(toast()).toHaveTextContent("Couldn't save");
    });

    it('makes the next frame the cover when the cover is hidden', async () => {
      await opened3();

      await user().click(detailsButton('Hide'));
      await user().keyboard('{Escape}');
      await advance(0);

      expect(showing()).toBe(preview(frameIds[1] as string));
      expect(badge(2)).toBeVisible();
      expect(sent).toEqual([{ id: ids.a2025, body: { hidden: true } }]);
    });

    it('hides the card when its last frame is hidden, and Undo brings it back', async () => {
      await opened3();
      await user().click(detailsButton('Hide'));
      await user().click(detailsButton('Hide'));

      await user().click(detailsButton('Hide'));
      await advance(0);

      expect(screen.queryByRole('dialog', { name: 'Burst frames' })).toBeNull();
      expect(showing()).toBe(preview(ids.b2025));
      await user().click(
        within(screen.getAllByRole('alertdialog')[0] as HTMLElement).getByRole('button', {
          name: 'Undo',
        }),
      );
      await advance(0);
      expect(await shown()).toBe(preview(frameIds[2] as string));
      expect(within(story()).queryByRole('button', { name: /^Open burst/ })).toBeNull();
      expect(sent).toHaveLength(4);
      expect(sent).toEqual(
        expect.arrayContaining([
          { id: frameIds[0], body: { hidden: true } },
          { id: frameIds[1], body: { hidden: true } },
          { id: frameIds[2], body: { hidden: true } },
          { id: frameIds[2], body: { hidden: false } },
        ]),
      );
    });
  });

  it('hides a burst once with its last frame, not again when another closes its frames', async () => {
    const other = { burstId: '0199a1b2-c3d4-7e5f-8a9b-0000000b2025', isCover: true, count: 2 };
    const otherCover = memory(ids.b2025, 2025, { burst: other });
    flashback.years = [yearGroup(2025, frame(ids.a2025, 0), otherCover)];
    server.use(
      burstAnswers((id) =>
        id === burstId
          ? frameIds.map(frame)
          : [otherCover, memory(ids.a2023, 2025, { burst: { ...other, isCover: false } })],
      ),
    );
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await openDetails();
    await user().click(detailsButton('Hide'));
    await user().click(detailsButton('Hide'));
    await user().click(detailsButton('Hide'));
    await advance(0);
    expect(await shown()).toBe(preview(ids.b2025));

    await user().click(badge(2));
    await screen.findByRole('img', { name: 'Frame 1 of 2' });
    await user().click(returnButton());
    await advance(0);

    expect(screen.queryByRole('dialog', { name: 'Burst frames' })).toBeNull();
    expect(sent.filter(({ id }) => id === frameIds.at(-1))).toHaveLength(1);
  });

  it('keeps the card on Hide, with its next frame as the cover', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();

    await user().click(button('Hide'));
    await advance(0);

    expect(opened).toEqual([burstId]);
    expect(sent).toEqual([{ id: ids.a2025, body: { hidden: true } }]);
    expect(await shown()).toBe(preview(frameIds[1] as string));
    expect(badge(2)).toBeVisible();
    await user().click(within(toast()).getByRole('button', { name: 'Undo' }));
    await advance(0);
    expect(showing()).toBe(preview(ids.a2025));
    expect(badge(3)).toBeVisible();
  });

  it("says Couldn't save and hides nothing when its frames do not load on Hide", async () => {
    server.use(burstAnswers(() => problemResponse(500, 'unknown')));
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(button('Pause'));

    await user().click(button('Hide'));
    await advance(8000);

    expect(toast()).toHaveTextContent("Couldn't save");
    expect(sent).toEqual([]);
    expect(showing()).toBe(preview(ids.a2025));
    expect(badge(3)).toBeVisible();
  });

  it('keeps its new cover when the story comes back to it much later', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(button('Hide'));
    await advance(0);
    await user().click(button('Pause'));
    await user().click(button('Next'));

    await advance(60 * 60_000);
    await user().click(button('Previous'));

    expect(await shown()).toBe(preview(frameIds[1] as string));
    expect(badge(2)).toBeVisible();
  });

  it("shows its new cover's blurhash, beside the next memory and on return, until that picture arrives", async () => {
    const colours = [
      [200, 40, 90],
      [30, 160, 80],
      [20, 60, 200],
    ];
    const coloured = (id: string, index: number) => {
      const pixels = Array.from({ length: 16 }, () => [...(colours[index] as number[]), 255]);
      return {
        ...frame(id, index),
        blurhash: encode(new Uint8ClampedArray(pixels.flat()), 4, 4, 1, 1),
      };
    };
    const painted: string[] = [];
    paintsBlurhashes(({ data }) => painted.push(data.slice(0, 3).join()));
    flashback.years = [yearGroup(2025, coloured(ids.a2025, 0), memory(ids.b2025, 2025))];
    const cover = holdProxy(preview(frameIds[1] as string));
    server.use(
      burstAnswers(() => frameIds.map(coloured)),
      cover.handler,
    );
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(button('Pause'));
    await user().click(button('Hide'));
    await advance(0);
    painted.length = 0;

    await user().click(button('Next'));
    await advance(0);
    expect(new Set(painted)).toEqual(new Set([String(colours[1])]));
    painted.length = 0;

    await user().click(button('Previous'));
    await advance(0);
    expect(new Set(painted)).toEqual(new Set([String(colours[1])]));
    expect(onScreen('canvas')).not.toBeNull();

    cover.release();
    expect(await shown()).toBe(preview(frameIds[1] as string));
    expect(onScreen('canvas')).toBeNull();
  });

  it('keeps a tapped year busy when its cover changed to a frame whose thumbnail was not shown', async () => {
    const newCover = preview(frameIds[1] as string);
    const { handler, release: answerCover } = holdProxy(newCover);
    server.use(handler);
    await openLanding();
    fireEvent.click(todayCard());
    await screen.findByRole('dialog', { name: storyName });
    await user().click(button('Pause'));
    await user().click(button('Hide'));
    await advance(0);
    await user().click(button('Close'));
    await screen.findByRole('link', { name: landingName });

    fireEvent.click(todayCard());
    await advance(5000);

    expect(screen.queryByRole('dialog')).toBeNull();
    answerCover();
    expect(await screen.findByRole('dialog', { name: storyName })).toBeVisible();
    expect(await shown()).toBe(newCover);
  });

  it('keeps a burst query only for a memory that is a burst', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2025');
    await shown();
    await openDetails();
    await user().keyboard('{Escape}');
    await advance(0);
    fireEvent.click(button('Next'));
    await shown();

    const bursts = router.options.context.queryClient
      .getQueryCache()
      .findAll({ queryKey: ['burst'] })
      .map(({ queryKey }) => queryKey);
    expect(bursts).toEqual([['burst', burstId]]);
  });

  it('downloads each frame preview once, and not the cover the story already holds', async () => {
    const received: string[] = [];
    server.use(proxyAnswers(received));
    await opened3();
    await framesArrived();
    await user().keyboard('{Escape}');
    await advance(0);
    await openDetails();
    await framesArrived();

    const framePreviews = frameIds.map(preview);
    expect(received.filter((url) => framePreviews.includes(url))).toEqual(framePreviews);
  });

  it("leaves the story's downloads alone while its frames move and close", async () => {
    const aborted: string[] = [];
    const received: string[] = [];
    const stalled = preview(ids.b2025);
    server.use(stalledProxy(stalled, aborted, received));
    await opened3();
    await framesArrived();
    await waitFor(() => {
      expect(received.filter((url) => url === stalled)).toHaveLength(aborted.length + 1);
    });
    const before = aborted.length;

    await user().keyboard('{ArrowRight}');
    await user().keyboard('{Escape}');
    await advance(0);

    expect(aborted).toHaveLength(before);
  });

  it('shows a frame from the network when its download fails', async () => {
    const failing = preview(frameIds[1] as string);
    server.use(
      proxyAnswers([], (url) =>
        url === failing ? new HttpResponse(null, { status: 500 }) : undefined,
      ),
    );
    await opened3();

    await waitFor(() => {
      expect(frameSources()).toEqual([`memory:${preview(ids.a2025)}`, failing]);
    });
  });

  it("shows a frame's blurhash beside the one shown until its picture arrives", async () => {
    const blurhash = 'LEHV6nWB2yk8pyo0adR*.7kCMdnj';
    paintsBlurhashes();
    server.use(
      burstAnswers(() => frameIds.map((id, index) => ({ ...frame(id, index), blurhash }))),
    );
    const next = holdProxy(preview(frameIds[1] as string));
    server.use(next.handler);
    await opened3();
    const canvases = () => details().querySelectorAll('canvas');
    await waitFor(() => {
      expect(canvases()).toHaveLength(2);
    });
    expect(
      within(details()).getByRole('img', { name: 'Frame 1 of 3' }).querySelector('canvas'),
    ).toBeNull();

    next.release();

    await waitFor(() => {
      expect(canvases()).toHaveLength(0);
    });
    expect(await framesArrived()).toEqual(frameIds.map(preview));
  });

  it('moves on from a card on Hide when it has one frame left', async () => {
    flashback.years = [
      yearGroup(
        2025,
        memory(ids.a2025, 2025, { burst: { burstId, isCover: true, count: 1 } }),
        memory(ids.b2025, 2025),
      ),
    ];
    await openStory('/day/2026-11-11?year=2025');
    await shown();

    await user().click(button('Hide'));
    await advance(0);

    expect(showing()).toBe(preview(ids.b2025));
    expect(opened).toEqual([]);
    expect(sent).toEqual([{ id: ids.a2025, body: { hidden: true } }]);
  });

  it('shows its cover while its frames load, and Try again when they fail', async () => {
    const answered = hold();
    let fails = true;
    server.use(
      burstAnswers(async () => {
        await answered.until;
        return fails ? problemResponse(500, 'unknown') : frameIds.map(frame);
      }),
    );
    const { container } = await openStory('/day/2026-11-11?year=2025');
    await shown();

    await user().click(badge(3));
    await screen.findByRole('dialog', { name: 'Burst frames' });
    expect(frameShown()).toEqual(['Frame 1 of 1']);
    expect(within(details()).queryByText(/^\d+ \/ \d+$/)).toBeNull();
    answered.release();
    await advance(8000);
    await within(details()).findByText("Couldn't load these frames");
    expect(await axeResults(container)).toHaveNoViolations();
    fails = false;
    await user().click(detailsButton('Try again'));

    expect(await within(details()).findByText('1 / 3')).toBeVisible();
    expect(within(details()).queryByText("Couldn't load these frames")).toBeNull();
  });

  it('says Anichron cannot be reached when its frames fail with 503', async () => {
    server.use(burstAnswers(() => problemResponse(503, 'service_unavailable')));
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(badge(3));
    await advance(8000);

    expect(
      await within(details()).findByText("Can't reach Anichron. Check your connection."),
    ).toBeVisible();
    expect(within(details()).getByRole('button', { name: 'Try again' })).toBeVisible();
  });

  it('keeps its loaded frames when a later read fails', async () => {
    let fails = false;
    server.use(
      burstAnswers(() =>
        fails ? problemResponse(503, 'service_unavailable') : frameIds.map(frame),
      ),
    );
    const { router } = await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(badge(3));
    await advance(0);
    expect(await within(details()).findByText('1 / 3')).toBeVisible();
    fails = true;
    act(() => {
      void router.options.context.queryClient.invalidateQueries({ queryKey: ['burst'] });
    });
    await advance(8000);

    expect(within(details()).getByText('1 / 3')).toBeVisible();
    expect(within(details()).queryByRole('button', { name: 'Try again' })).toBeNull();
  });

  it('keeps loading its frames through a star given while they load', async () => {
    const answered = hold();
    server.use(
      burstAnswers(async () => {
        await answered.until;
        return frameIds.map(frame);
      }),
    );
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(badge(3));
    await screen.findByRole('dialog', { name: 'Burst frames' });

    await user().click(detailsButton('Star'));
    answered.release();

    expect(await within(details()).findByText('1 / 3')).toBeVisible();
  });

  it('shows its cover with its badge for 5 s, as one memory', async () => {
    const { container } = await openStory('/day/2026-11-11?year=2025');
    await shown();

    expect(within(story()).getByRole('img', { name: 'Burst, 2025, 1 of 2' })).toBeVisible();
    expect(showing()).toBe(preview(ids.a2025));
    expect(badge(3)).toBeVisible();
    await advance(4999);
    expect(showing()).toBe(preview(ids.a2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
    expect(within(story()).queryByRole('button', { name: /^Open burst/ })).toBeNull();
    expect(opened).toEqual([]);
    await user().click(button('Previous'));
    expect(await axeResults(container)).toHaveNoViolations();
  });
});
