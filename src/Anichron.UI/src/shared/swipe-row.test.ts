import { describe, expect, it } from 'vitest';
import { offsetOf, settles, startsDrag, velocityOf } from './swipe-row';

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

  it('opens on a quick flick left, however short', () => {
    expect(settles(-20, -0.6)).toBe(true);
    expect(settles(-20, -0.5)).toBe(false);
  });

  it('stays where half its actions put it when moving right slowly or quickly', () => {
    expect(settles(-150, 0.3)).toBe(true);
    expect(settles(-60, 2)).toBe(false);
  });
});

describe('a pointer on a row', () => {
  it('drags the row only once it moved further sideways than the slop and than up or down', () => {
    expect(startsDrag(-9, 2)).toBe(true);
    expect(startsDrag(9, -2)).toBe(true);
    expect(startsDrag(-8, 0)).toBe(false);
    expect(startsDrag(-20, 21)).toBe(false);
    expect(startsDrag(-20, -20)).toBe(false);
  });

  it('measures its speed in pixels a millisecond over its last move', () => {
    expect(velocityOf({ x: 100, at: 1000 }, { x: 40, at: 1020 })).toBe(-3);
    expect(velocityOf({ x: 100, at: 1000 }, { x: 110, at: 1000 })).toBe(10);
  });
});
