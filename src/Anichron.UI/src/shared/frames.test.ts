import { describe, expect, it } from 'vitest';
import { axisOf } from './frames';

describe('the axis of a drag', () => {
  it.each([
    [0, 0, null],
    [9, 0, null],
    [-9, 9, null],
    [10, 0, 'x'],
    [-10, 0, 'x'],
    [11, -10, 'x'],
    [0, 10, 'y'],
    [10, -10, 'y'],
    [-3, -12, 'y'],
  ])('after a move of %i, %i px is %s', (dx, dy, axis) => {
    expect(axisOf(dx, dy)).toBe(axis);
  });
});
