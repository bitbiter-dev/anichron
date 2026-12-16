import { describe, expect, it } from 'vitest';
import { createTabSwipe } from './tab-swipe';

function swipeOn(start: number, count = 3) {
  return createTabSwipe({ count, start, width: count * 80, x: 100, y: 50 });
}

describe('a tab swipe', () => {
  it('never moves without a lit tab', () => {
    const swipe = swipeOn(-1);

    expect(swipe.move(200, 50, 1010)).toBeNull();
    expect(swipe.release(1010)).toBeNull();
  });
});

describe('a flick on a tab swipe', () => {
  it.each([
    [799, 0],
    [800, 1],
  ])('at %s px/s to the right settles on tab %s', (speed, settled) => {
    const swipe = swipeOn(0);
    swipe.move(110, 50, 1000);
    swipe.move(110 + speed / 100, 50, 1010);

    expect(swipe.release(1010)).toBe(settled);
  });

  it.each([
    [799, 2],
    [800, 1],
  ])('at %s px/s to the left settles on tab %s', (speed, settled) => {
    const swipe = swipeOn(2);
    swipe.move(90, 50, 1000);
    swipe.move(90 - speed / 100, 50, 1010);

    expect(swipe.release(1010)).toBe(settled);
  });

  it('goes on to the tab past the finger, not back to the one after the start', () => {
    const swipe = swipeOn(0);
    swipe.move(200, 50, 1000);
    swipe.move(210, 50, 1010);

    expect(swipe.release(1010)).toBe(2);
  });

  it('stops at the last tab', () => {
    const swipe = swipeOn(1, 2);
    swipe.move(150, 50, 1000);
    swipe.move(170, 50, 1010);

    expect(swipe.release(1010)).toBe(1);
  });

  it('stops at the first tab', () => {
    const swipe = swipeOn(0, 2);
    swipe.move(150, 50, 1000);
    swipe.move(100, 50, 1010);

    expect(swipe.release(1010)).toBe(0);
  });

  it('takes its speed from the last move and the latest earlier one', () => {
    const swipe = swipeOn(0);
    swipe.move(50, 50, 1000);
    swipe.move(125, 50, 1090);
    swipe.move(120, 50, 1100);
    swipe.move(130, 50, 1100);

    expect(swipe.release(1100)).toBe(0);
  });

  it('has no speed when every move came at once', () => {
    const swipe = swipeOn(0);
    swipe.move(115, 50, 1000);
    swipe.move(130, 50, 1000);

    expect(swipe.release(1000)).toBe(0);
  });

  it('has no speed after a single move', () => {
    const swipe = swipeOn(0);
    swipe.move(130, 50, 1000);

    expect(swipe.release(1000)).toBe(0);
  });

  it.each([
    [1110, 1],
    [1111, 0],
  ])('released at %s, after the finger stopped at 1010, settles on tab %s', (released, settled) => {
    const swipe = swipeOn(0);
    swipe.move(110, 50, 1000);
    swipe.move(130, 50, 1010);

    expect(swipe.release(released)).toBe(settled);
  });
});
