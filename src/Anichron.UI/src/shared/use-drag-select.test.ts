import { describe, expect, it } from 'vitest';
import { edgeDirection, slideOf } from './use-drag-select';

describe('edgeDirection', () => {
  it.each([
    [0, -1],
    [179, -1],
    [180, 0],
    [400, 0],
    [720, 0],
    [721, 1],
    [800, 1],
  ])('at %i px of an 800 px window, under a row ending at 100 px, scrolls %i', (y, direction) => {
    expect(edgeDirection(y, 100, 800)).toBe(direction);
  });
});

describe('slideOf', () => {
  it.each([
    [0, 0, null],
    [9, 0, null],
    [-9, 9, null],
    [10, 0, 'paint'],
    [-10, 0, 'paint'],
    [11, -10, 'paint'],
    [0, 10, 'scroll'],
    [10, -10, 'scroll'],
    [-3, -12, 'scroll'],
  ])('a move of %i, %i px decides %s', (dx, dy, way) => {
    expect(slideOf(dx, dy)).toBe(way);
  });
});
