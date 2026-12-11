import { describe, expect, it } from 'vitest';
import { knobPlace } from './tab-knob';

describe('the tab knob off the route tree', () => {
  it('is absent when no tab is lit', () => {
    expect(knobPlace([undefined, undefined])).toBeUndefined();
  });

  it('sits under the one lit tab', () => {
    expect(knobPlace([undefined, undefined, 'page', undefined])).toEqual({
      width: '25%',
      transform: 'translateX(200%)',
    });
  });
});
