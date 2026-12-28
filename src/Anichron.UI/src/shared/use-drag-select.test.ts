import { describe, expect, it } from 'vitest';
import { edgeDirection } from './use-drag-select';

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
