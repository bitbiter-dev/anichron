import { describe, expect, it } from 'vitest';
import { createTabSwipe } from './tab-swipe';

function swipeOn(start: number, count = 3) {
  const swipe = createTabSwipe({ count, start, width: count * 80 });
  swipe.press(100, 50);
  return swipe;
}

describe('a tab swipe', () => {
  it('stays a tap while the press moves less than the lock', () => {
    const swipe = swipeOn(0);

    expect(swipe.move(109, 50, 1010)).toBeNull();
    expect(swipe.move(91, 59, 1020)).toBeNull();
    expect(swipe.release()).toBeNull();
  });

  it('follows the finger in tabs once the press moves sideways past the lock', () => {
    const swipe = swipeOn(1);

    expect(swipe.move(110, 50, 1010)).toBe(1.125);
    expect(swipe.move(80, 70, 1020)).toBe(0.75);
  });

  it('ends for good when the press first moves up or down past the lock', () => {
    const swipe = swipeOn(0);

    expect(swipe.move(105, 61, 1010)).toBeNull();
    expect(swipe.move(200, 61, 1020)).toBeNull();
    expect(swipe.release()).toBeNull();
  });

  it('holds the knob inside the pill', () => {
    const swipe = swipeOn(1);

    expect(swipe.move(400, 50, 1010)).toBe(2);
    expect(swipe.move(-400, 50, 1020)).toBe(0);
  });

  it('never moves without a lit tab', () => {
    const swipe = swipeOn(-1);

    expect(swipe.move(200, 50, 1010)).toBeNull();
    expect(swipe.release()).toBeNull();
  });

  it('never moves before a press', () => {
    const swipe = createTabSwipe({ count: 3, start: 0, width: 240 });

    expect(swipe.move(200, 50, 1010)).toBeNull();
    expect(swipe.release()).toBeNull();
  });

  it.each([
    [139, 0],
    [141, 1],
    [70, 0],
  ])('settles a slow release at %s under the nearest tab, %s', (x, settled) => {
    const swipe = swipeOn(0);
    swipe.move(x - 10, 50, 1000);
    swipe.move(x, 50, 2000);

    expect(swipe.release()).toBe(settled);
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

    expect(swipe.release()).toBe(settled);
  });

  it.each([
    [799, 2],
    [800, 1],
  ])('at %s px/s to the left settles on tab %s', (speed, settled) => {
    const swipe = swipeOn(2);
    swipe.move(90, 50, 1000);
    swipe.move(90 - speed / 100, 50, 1010);

    expect(swipe.release()).toBe(settled);
  });

  it('goes on to the tab past the finger, not back to the one after the start', () => {
    const swipe = swipeOn(0);
    swipe.move(200, 50, 1000);
    swipe.move(210, 50, 1010);

    expect(swipe.release()).toBe(2);
  });

  it('stops at the last tab', () => {
    const swipe = swipeOn(1, 2);
    swipe.move(150, 50, 1000);
    swipe.move(170, 50, 1010);

    expect(swipe.release()).toBe(1);
  });

  it('stops at the first tab', () => {
    const swipe = swipeOn(0, 2);
    swipe.move(150, 50, 1000);
    swipe.move(100, 50, 1010);

    expect(swipe.release()).toBe(0);
  });

  it('takes its speed from the last move and the latest earlier one', () => {
    const swipe = swipeOn(0);
    swipe.move(50, 50, 1000);
    swipe.move(125, 50, 1090);
    swipe.move(120, 50, 1100);
    swipe.move(130, 50, 1100);

    expect(swipe.release()).toBe(0);
  });

  it('has no speed when every move came at once', () => {
    const swipe = swipeOn(0);
    swipe.move(115, 50, 1000);
    swipe.move(130, 50, 1000);

    expect(swipe.release()).toBe(0);
  });

  it('has no speed after a single move', () => {
    const swipe = swipeOn(0);
    swipe.move(130, 50, 1000);

    expect(swipe.release()).toBe(0);
  });

  it('starts afresh on the next press', () => {
    const swipe = swipeOn(0);
    swipe.move(115, 50, 1000);
    swipe.move(110, 50, 2015);
    swipe.press(200, 50);

    expect(swipe.move(205, 50, 2010)).toBeNull();
    swipe.move(230, 50, 2020);
    expect(swipe.release()).toBe(0);
  });
});
