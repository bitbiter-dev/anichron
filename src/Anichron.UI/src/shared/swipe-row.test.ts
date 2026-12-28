import { describe, expect, it } from 'vitest';
import { offsetOf, settles } from './swipe-row';

describe('a swiped row', () => {
  it('follows the finger between shut and fully open', () => {
    expect(offsetOf(0, -60)).toBe(-60);
    expect(offsetOf(-176, 40)).toBe(-136);
  });

  it('opens no further than its two actions', () => {
    expect(offsetOf(0, -400)).toBe(-176);
    expect(offsetOf(-176, -1)).toBe(-176);
  });

  it('never slides right of shut', () => {
    expect(offsetOf(0, 30)).toBe(0);
    expect(offsetOf(-176, 400)).toBe(0);
  });
});

describe('a released row', () => {
  it('opens once dragged past half its actions', () => {
    expect(settles(-89, 0)).toBe(true);
    expect(settles(-88, 0)).toBe(false);
    expect(settles(-30, 0)).toBe(false);
  });

  it.each([
    [-800, true],
    [-799, false],
  ])('after a short drag left at %s px/s opens: %s', (speed, opened) => {
    expect(settles(-20, speed)).toBe(opened);
  });

  it('stays where half its actions put it when moving right slowly or quickly', () => {
    expect(settles(-150, 300)).toBe(true);
    expect(settles(-60, 2000)).toBe(false);
  });
});
