import { describe, expect, it } from 'vitest';
import { knobPlace } from './tab-knob';

describe('the tab knob off the route tree', () => {
  it('is absent when no tab is lit', () => {
    expect(knobPlace([undefined, undefined])).toBeUndefined();
  });
});
