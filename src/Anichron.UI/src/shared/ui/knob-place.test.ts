import { describe, expect, it } from 'vitest';
import { knobPlace } from './knob-place';

describe('a knob with no chosen option', () => {
  it('is absent', () => {
    expect(knobPlace([undefined, undefined])).toBeUndefined();
  });
});
