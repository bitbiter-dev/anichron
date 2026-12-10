import { describe, expect, it } from 'vitest';
import { tabKnob } from './tab-knob';

describe('the tab knob off the route tree', () => {
  it('is absent when no tab is lit', () => {
    expect(tabKnob([undefined, undefined])).toBeUndefined();
  });

  it('sits under the one lit tab', () => {
    expect(tabKnob([undefined, undefined, 'page', undefined])).toEqual({
      width: '25%',
      transform: 'translateX(200%)',
    });
  });
});
