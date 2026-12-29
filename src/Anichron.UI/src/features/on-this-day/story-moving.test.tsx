import { fireEvent, screen, within } from '@testing-library/react';
import { act } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { keptSource as fromMemoryOf } from '../../test/object-urls';
import { laysOut } from '../../test/layout';
import { secondFinger } from '../../test/second-finger';
import { reduceMotion } from '../../test/reduced-motion';
import { advance, user } from '../../test/time';
import {
  ids,
  preview,
  story,
  button,
  showing,
  drag,
  swipe,
  pushLands,
  failure,
  middle,
  track,
  onScreen,
  segment,
  segmentStates,
  circle,
  picture,
  shown,
  openStory,
  serveThreeYears,
  previewsNotPrefetched,
} from '../../test/story';

beforeEach(serveThreeYears);

describe('moving through a story', () => {
  it('goes to the next memory and back with the Next and Previous buttons', async () => {
    const { container } = await openStory('/day/2026-11-11?year=2025');
    await shown();

    await user().click(button('Next'));
    expect(showing()).toBe(preview(ids.b2025));
    expect(segmentStates()).toEqual(['seen', 'playing']);
    await user().click(button('Previous'));
    expect(showing()).toBe(preview(ids.a2025));
    expect(segmentStates()).toEqual(['playing', 'next']);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it("goes back from a year group's first memory to the previous year group's last", async () => {
    await openStory('/day/2026-11-11?year=2021');
    await shown();

    await user().click(button('Previous'));

    expect(await shown()).toBe(preview(ids.a2023));
    await pushLands();
    await user().click(button('Previous'));
    expect(await shown()).toBe(preview(ids.b2025));
    await pushLands();
    expect(within(story()).getByText('1 year ago, today')).toBeVisible();
  });

  it('goes back within a later year group', async () => {
    await openStory('/day/2026-11-11?year=2021');
    await user().click(button('Next'));

    await user().click(button('Previous'));

    expect(showing()).toBe(preview(ids.a2021));
  });

  it("starts the story's first memory over when going back from it", async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await advance(3000);

    await user().click(button('Previous'));
    await advance(4999);
    expect(showing()).toBe(preview(ids.a2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('closes when going forward from the last memory', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2021');
    await shown();
    await user().click(button('Next'));
    await shown();

    await user().click(button('Next'));
    await advance(0);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(router.state.location.href).toBe('/');
  });

  it('gives a memory its full 5 s again when returning to it', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await advance(3000);
    await user().click(button('Next'));
    await shown();
    await advance(3000);

    await user().click(button('Previous'));
    await shown();
    await advance(4999);
    expect(showing()).toBe(preview(ids.a2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('starts the next memory on its own clock, not the one it left', async () => {
    previewsNotPrefetched();
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await advance(3000);

    await user().click(button('Next'));
    await advance(2000);
    expect(await shown()).toBe(preview(ids.b2025));
    await advance(4999);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('starts no clock from a picture it moved away from before it decoded', async () => {
    previewsNotPrefetched();
    await openStory('/day/2026-11-11?year=2025');

    fireEvent.load(picture());
    fireEvent.click(button('Next'));
    await advance(9999);

    expect(within(story()).queryByText(failure)).toBeNull();
    expect(segment(1)).toHaveStyle({ animationPlayState: 'paused' });
  });

  it('starts the progress of a memory over when returning to it', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    const first = onScreen('ol > li > span');

    await user().click(button('Previous'));

    expect(onScreen('ol > li > span')).not.toBe(first);
    expect(onScreen('ol > li > span')?.getAttribute('data-state')).toBe('playing');
  });

  it('goes to the next memory from a tap in the middle third, which is no extra button', async () => {
    const { container } = await openStory('/day/2026-11-11?year=2025');
    await shown();

    expect(
      within(story())
        .getAllByRole('button')
        .map((zone) => zone.getAttribute('aria-label')),
    ).toEqual(['Previous', 'Next', 'Pause', 'Close', 'Star', 'Like', 'Hide']);
    await user().click(middle());
    expect(showing()).toBe(preview(ids.b2025));
    expect(circle()).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it.each([
    ['{ArrowRight}', preview(ids.b2025)],
    ['{Shift>}{ArrowRight}{/Shift}', preview(ids.a2023)],
    ['{ArrowRight}{ArrowLeft}{ArrowRight}', preview(ids.b2025)],
    ['{Shift>}{ArrowRight}{ArrowRight}{ArrowLeft}{/Shift}', preview(ids.a2023)],
    ['{Alt>}{ArrowRight}{/Alt}', preview(ids.a2025)],
    ['{Control>}{ArrowRight}{/Control}', preview(ids.a2025)],
    ['{Meta>}{ArrowRight}{/Meta}', preview(ids.a2025)],
    ['{ArrowDown}x', preview(ids.a2025)],
  ])('moves with the keys %s', async (keys, shows) => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();

    await user().keyboard(keys);

    expect(showing()).toBe(shows);
  });

  it('moves when a zone is pressed with Enter or Space', async () => {
    await openStory('/day/2026-11-11?year=2025');
    act(() => {
      button('Next').focus();
    });

    await user().keyboard('{Enter}');
    expect(showing()).toBe(preview(ids.b2025));
    act(() => {
      button('Previous').focus();
    });
    await user().keyboard(' ');
    expect(showing()).toBe(preview(ids.a2025));
  });

  it('stops listening to the keys once closed', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2021');
    await user().click(button('Next'));
    await user().click(button('Close'));
    await advance(0);
    const closed = router.history.location.state.__TSR_key;

    await user().keyboard('{ArrowRight}{ArrowRight}');
    await advance(0);

    expect(router.history.location.state.__TSR_key).toBe(closed);
  });

  it('moves with the keys while a zone has focus, and closes with Escape', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2025');
    act(() => {
      button('Next').focus();
    });

    await user().keyboard('{ArrowRight}');
    expect(showing()).toBe(preview(ids.b2025));
    await user().keyboard('{Escape}');
    await advance(0);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(router.state.location.href).toBe('/');
  });
});

describe('swiping through a story', () => {
  const barOpacity = () =>
    (story().querySelector('[data-floating]') as HTMLElement).style.getPropertyValue(
      '--bar-opacity',
    );

  it.each([
    ['left, into the next year', '2023', 0, -200, '0.609375'],
    ['right, into the year before', '2023', 0, 200, '0.609375'],
    ['halfway into another year', '2023', 0, -512, '0'],
    ['past halfway into another year', '2023', 0, -800, '0'],
    ['left, within the year', '2025', 0, -200, '1'],
    ['right, within the year', '2025', 1, 200, '1'],
    ['left from the last memory of a year', '2025', 1, -200, '0.609375'],
  ])('fades the bottom bar when dragged %s', async (_, year, nexts, x, opacity) => {
    await openStory(`/day/2026-11-11?year=${year}`);
    for (let tap = 0; tap < nexts; tap++) fireEvent.click(button('Next'));
    await shown();

    const release = await drag(x, 0);
    expect(barOpacity()).toBe(opacity);
    await release();

    expect(barOpacity()).toBe('1');
  });

  const titleBar = () =>
    within(story()).getByRole('status').closest('.pointer-events-none') as HTMLElement;
  const neighbourTitles = () =>
    [...track().querySelectorAll('[inert]')].map((neighbour) => ({
      title: neighbour.querySelector('[role=status]')?.textContent ?? null,
      segments: [...neighbour.querySelectorAll('ol > li > span')].map((span) =>
        span.getAttribute('data-state'),
      ),
    }));

  it('carries the title bar along a drag into another year, beside the next one', async () => {
    const { container } = await openStory('/day/2026-11-11?year=2023');
    await shown();

    const release = await drag(-200, 0);

    expect(titleBar().style.transform).toBe('translateX(-200px)');
    expect(neighbourTitles()).toEqual([
      { title: '1 year ago, today', segments: ['seen', 'next'] },
      { title: '5 years ago, today', segments: ['next', 'next'] },
    ]);
    expect(await axeResults(container)).toHaveNoViolations();
    await release();
    expect(titleBar().style.transform).toBe('none');
    expect(within(story()).getByRole('status')).toHaveTextContent('5 years ago, today');
  });

  it.each([
    ['right, into the year before', '2023', 0, 200, 'translateX(200px)'],
    ['left, within the year', '2025', 0, -200, 'none'],
    ['right, within the year', '2025', 1, 200, 'none'],
    ['left from the last memory of a year', '2025', 1, -200, 'translateX(-200px)'],
  ])(
    'moves the title bar when dragged %s only across years',
    async (_, year, nexts, x, transform) => {
      await openStory(`/day/2026-11-11?year=${year}`);
      for (let tap = 0; tap < nexts; tap++) fireEvent.click(button('Next'));
      await shown();

      const release = await drag(x, 0);

      expect(titleBar().style.transform).toBe(transform);
      await release();
    },
  );

  it('gives a neighbour within the year no title bar of its own', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();

    const release = await drag(-200, 0);

    expect(neighbourTitles()).toEqual([{ title: null, segments: [] }]);
    await release();
  });

  it.each([
    ['left to the next memory, across its year group', -60, 0, preview(ids.a2021)],
    ['right to the previous memory, across its year group', 60, 59, preview(ids.b2025)],
    ['left, not along a short drag', -59, 0, preview(ids.a2023)],
    ['right, not along a short drag', 59, 0, preview(ids.a2023)],
    ['up, not at all', 0, -200, preview(ids.a2023)],
    ['down along a short drag, not at all', 0, 59, preview(ids.a2023)],
    ['diagonally down, not sideways', -60, 60, null],
  ])('goes %s', async (_, x, y, shows) => {
    await openStory('/day/2026-11-11?year=2023');

    await swipe(x, y);
    await advance(0);

    expect(screen.queryByRole('dialog') && showing()).toBe(shows);
  });

  it('closes with a swipe or drag down', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2023');

    await swipe(0, 60, button('Next'));
    await advance(0);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(router.state.location.href).toBe('/');
  });

  it('springs back from a swipe past the last memory', async () => {
    await openStory('/day/2026-11-11?year=2021');
    fireEvent.click(button('Next'));

    await swipe(-300, 0);
    await advance(0);

    expect(story()).toBeVisible();
    expect(showing()).toBe(preview(ids.b2021));
    expect(track().style.transform).toBe('none');
  });

  it('springs back from a swipe before the first memory', async () => {
    await openStory('/day/2026-11-11?year=2025');

    await swipe(300, 0);

    expect(showing()).toBe(preview(ids.a2025));
    expect(segment(0)).toHaveAttribute('data-state', 'playing');
  });

  it.each([
    ['before the first memory', '2025', 300, 'translateX(60px)'],
    ['past the last memory', '2021', -300, 'translateX(-60px)'],
    ['towards a memory', '2023', -300, 'translateX(-300px)'],
  ])('holds back the track when dragged %s', async (_, year, x, transform) => {
    await openStory(`/day/2026-11-11?year=${year}`);
    if (year === '2021') fireEvent.click(button('Next'));

    const release = await drag(x, 0);

    expect(track().style.transform).toBe(transform);
    await release();
  });

  it('carries the memories along the finger, with the neighbours beside it out of reach', async () => {
    const { container } = await openStory('/day/2026-11-11?year=2023');
    await shown();

    const release = await drag(-200, 0);

    expect(track().style.transform).toBe('translateX(-200px)');
    const neighbours = [...track().querySelectorAll('[inert]')];
    expect(neighbours).toHaveLength(2);
    expect(neighbours.map((neighbour) => neighbour.getAttribute('aria-hidden'))).toEqual([
      'true',
      'true',
    ]);
    expect(within(story()).getAllByRole('img')).toHaveLength(1);
    expect(
      neighbours.map((neighbour) => neighbour.querySelector('img')?.getAttribute('src')),
    ).toEqual([fromMemoryOf(preview(ids.b2025)), fromMemoryOf(preview(ids.a2021))]);
    expect(await axeResults(container)).toHaveNoViolations();
    await release();
  });

  it('settles on the next memory where the finger let go, gliding the rest of the way', async () => {
    await openStory('/day/2026-11-11?year=2023');
    laysOut(1024, { next: { left: 1024, width: 1024 } });
    await drag(-200, 0);
    fireEvent.pointerUp(middle(), { clientX: 0, clientY: 300, pointerId: 1, isPrimary: true });
    await advance(16);

    expect(showing()).toBe(preview(ids.a2021));
    expect(track().style.transform).toMatch(/^translateX\(\d+(\.\d+)?px\)$/);
    expect(barOpacity()).toBe('0');
    await advance(2000);
    expect(track().style.transform).toBe('none');
    expect(barOpacity()).toBe('1');
  });

  it('settles on the previous memory gliding from the left', async () => {
    await openStory('/day/2026-11-11?year=2023');
    laysOut(1024, { previous: { left: -1024, width: 1024 } });
    await drag(200, 0);
    fireEvent.pointerUp(middle(), { clientX: 400, clientY: 300, pointerId: 1, isPrimary: true });
    await advance(16);

    expect(showing()).toBe(preview(ids.b2025));
    expect(track().style.transform).toMatch(/^translateX\(-\d+(\.\d+)?px\)$/);
    await advance(2000);
  });

  it('cuts to the next memory under reduced motion', async () => {
    reduceMotion();
    await openStory('/day/2026-11-11?year=2023');
    await drag(-200, 0);

    fireEvent.pointerUp(middle(), { clientX: 0, clientY: 300, pointerId: 1, isPrimary: true });
    await advance(16);

    expect(showing()).toBe(preview(ids.a2021));
    expect(track().style.transform).toBe('none');
    await advance(2000);
  });

  it("stops a memory's time while the track is dragged, and runs it on after a spring back", async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();

    const release = await drag(-30, 0);
    await advance(10_000);
    expect(showing()).toBe(preview(ids.a2025));
    expect(segment(0).style.animationPlayState).toBe('paused');
    await release();
    expect(segment(0).style.animationPlayState).toBe('running');
    await advance(3000);

    expect(showing()).toBe(preview(ids.b2025));
  });

  it('moves only by the swipe when it starts and ends on one zone', async () => {
    await openStory('/day/2026-11-11?year=2025');
    vi.spyOn(button('Next'), 'getBoundingClientRect').mockReturnValue(
      DOMRect.fromRect({ x: 0, y: 0, width: 1000, height: 1000 }),
    );

    await swipe(-60, 0, button('Next'));
    expect(showing()).toBe(preview(ids.b2025));
    await user().click(button('Next'));
    expect(showing()).toBe(preview(ids.a2023));
  });

  it('takes a press with Enter right after a swipe', async () => {
    await openStory('/day/2026-11-11?year=2025');

    await swipe(-60, 0);
    act(() => {
      button('Next').focus();
    });
    await user().keyboard('{Enter}');

    expect(showing()).toBe(preview(ids.a2023));
  });

  it('keeps the browser from scrolling while swiping', async () => {
    await openStory('/day/2026-11-11?year=2025');

    const player = middle().parentElement?.parentElement as HTMLElement;
    expect(player.style.touchAction).toBe('none');
  });
});

describe('pulling a story down', () => {
  const card = () => middle().parentElement?.parentElement as HTMLElement;
  const backdrop = () => card().previousElementSibling as HTMLElement;
  const fill = () => card().firstElementChild as HTMLElement;
  const slowly = 500;

  it('shrinks the story into a rounded card that follows the finger, and fades the backdrop', async () => {
    await openStory('/day/2026-11-11?year=2023');
    expect(backdrop()).toHaveClass('bg-player');
    expect(card().style.transform).toBe('none');

    const release = await drag(0, 384);

    expect(card().style.transform).toBe('translateY(384px) scale(0.8)');
    expect(card().style.borderRadius).toBe('24px');
    expect(fill()).toHaveClass('bg-player');
    expect(fill().style.opacity).toBe('1');
    expect(backdrop().style.opacity).toBe('0.5');
    await release();
  });

  it('shrinks no further than a card of 60%, with no backdrop left', async () => {
    await openStory('/day/2026-11-11?year=2023');

    const release = await drag(0, 1000);

    expect(card().style.transform).toBe('translateY(1000px) scale(0.6)');
    expect(backdrop().style.opacity).toBe('0');
    await release();
  });

  it('springs back when released short of a third of the screen', async () => {
    await openStory('/day/2026-11-11?year=2023');

    await swipe(0, 255, middle(), slowly);

    expect(story()).toBeVisible();
    expect(card().style.transform).toBe('none');
    expect(card().style.borderRadius).toBe('0px');
    expect(backdrop().style.opacity).toBe('1');
  });

  it('closes when released past a third of the screen', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2023');

    await swipe(0, 256, middle(), slowly);
    await advance(0);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(router.state.location.href).toBe('/');
  });

  it('springs back from a slow short pull', async () => {
    await openStory('/day/2026-11-11?year=2023');

    await swipe(0, 60, middle(), slowly);

    expect(story()).toBeVisible();
  });

  it('keeps springing back while a sideways swipe follows a short pull', async () => {
    await openStory('/day/2026-11-11?year=2023');
    await drag(0, 200, middle(), slowly);
    fireEvent.pointerUp(middle(), { clientX: 200, clientY: 500, pointerId: 1, isPrimary: true });
    await advance(50);
    expect(card().style.transform).toMatch(/^translateY/);

    const release = await drag(-30, 0, middle(), 1000);

    expect(card().style.transform).toBe('none');
    await release();
  });

  it('goes on from the finger after a second swipe that caught the first springing back', async () => {
    await openStory('/day/2026-11-11?year=2023');
    await drag(-100, 0, middle(), slowly);
    fireEvent.pointerUp(middle(), { clientX: 100, clientY: 300, pointerId: 1, isPrimary: true });
    await advance(50);
    await drag(-30, 0);
    expect(track().style.transform).toBe('translateX(-30px)');

    fireEvent.pointerUp(middle(), { clientX: 170, clientY: 300, pointerId: 1, isPrimary: true });
    await advance(16);

    expect(track().style.transform).toBe('translateX(-30px)');
    await advance(2000);
  });

  it('only fades the backdrop under reduced motion', async () => {
    reduceMotion();
    await openStory('/day/2026-11-11?year=2023');

    const release = await drag(0, 384);

    expect(card().style.transform).toBe('none');
    expect(card().style.borderRadius).toBe('0px');
    expect(fill().style.opacity).toBe('0.5');
    expect(backdrop().style.opacity).toBe('0.5');
    await release();
  });

  it('pulls along a drag exactly as far down as sideways', async () => {
    await openStory('/day/2026-11-11?year=2023');

    const release = await drag(-384, 384);

    expect(backdrop().style.opacity).toBe('0.5');
    expect(track().style.transform).toBe('none');
    await release();
  });

  it("runs a memory's time on through a pull that springs back", async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();

    await swipe(0, 100, middle(), slowly);
    await advance(5000);

    expect(showing()).toBe(preview(ids.b2025));
  });

  it('neither moves, shrinks the story nor fades the backdrop when swiped sideways, even dipping down', async () => {
    await openStory('/day/2026-11-11?year=2025');

    const release = await drag(-200, 150);

    expect(card().style.transform).toBe('none');
    expect(backdrop().style.opacity).toBe('1');
    expect(track().style.transform).toBe('translateX(-200px)');
    await release();
  });
});

describe('a second finger in a story', () => {
  const elsewhere = { clientX: 700, clientY: 300 };
  const firstFinger = {
    clientX: 200,
    clientY: 300,
    pointerId: 1,
    isPrimary: true,
    button: 0,
    pointerType: 'touch',
  };
  const close = () => within(story()).queryByRole('button', { name: 'Close' });

  async function openMiddleYear() {
    await openStory('/day/2026-11-11?year=2023');
    await shown();
  }

  describe.each([
    ['sideways, short of the next memory', -30, 0],
    ['down, short of closing', 0, 50],
  ])('while the first drags %s', (_, x, y) => {
    it('does nothing with a tap, on a zone or a button', async () => {
      await openMiddleYear();
      const release = await drag(x, y);

      await secondFinger(elsewhere).tap(button('Next'));
      await secondFinger(elsewhere).tap(button('Previous'));
      await secondFinger(elsewhere).tap(button('Close'));

      expect(showing()).toBe(preview(ids.a2023));
      await release();
      expect(showing()).toBe(preview(ids.a2023));
    });

    it('does nothing with a hold', async () => {
      await openMiddleYear();
      const release = await drag(x, y);

      const second = secondFinger(elsewhere);
      second.down(button('Next'));
      await advance(600);

      expect(close()).toBeVisible();
      await second.lift(button('Next'));
      await release();
      expect(showing()).toBe(preview(ids.a2023));
    });

    it('does nothing with a swipe', async () => {
      await openMiddleYear();
      const release = await drag(x, y);

      const second = secondFinger(elsewhere);
      second.down(button('Next'));
      second.move({ clientX: 300, clientY: 300 });
      await advance(16);
      await second.lift(button('Next'));

      await release();
      expect(showing()).toBe(preview(ids.a2023));
    });
  });

  it('does not end the hold of the first', async () => {
    await openMiddleYear();
    fireEvent.pointerDown(middle(), firstFinger);
    await advance(600);
    expect(close()).toBeNull();

    await secondFinger(elsewhere).tap(button('Next'));
    expect(close()).toBeNull();

    fireEvent.pointerUp(middle(), firstFinger);
    await advance(0);
    expect(close()).toBeVisible();
    expect(showing()).toBe(preview(ids.a2023));
  });

  it('leaves the next touch to work once the first has lifted, even while it still rests', async () => {
    await openMiddleYear();
    const release = await drag(-30, 0);
    secondFinger(elsewhere).down(button('Next'));
    await release();

    await secondFinger(elsewhere, 3).tap(button('Next'));

    expect(showing()).toBe(preview(ids.a2021));
  });

  it('works as usual once the browser has cancelled the first', async () => {
    await openMiddleYear();
    fireEvent.pointerDown(middle(), firstFinger);
    fireEvent.pointerCancel(middle(), firstFinger);

    await secondFinger(elsewhere).tap(button('Next'));

    expect(showing()).toBe(preview(ids.a2021));
  });

  it('works as usual after a lift that never came, once a new first finger lands', async () => {
    await openMiddleYear();
    fireEvent.pointerDown(middle(), firstFinger);

    const landed = { ...firstFinger, pointerId: 5 };
    fireEvent.pointerDown(button('Next'), landed);
    fireEvent.pointerUp(button('Next'), landed);
    await advance(100);

    expect(showing()).toBe(preview(ids.a2021));
    fireEvent.pointerCancel(window, firstFinger);
  });
});
