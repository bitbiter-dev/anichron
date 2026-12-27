import { describe, expect, it } from 'vitest';
import { staysPut } from './selection-route';

function place(key: string, search: object = {}, pathname = '/hidden') {
  return { pathname, search, state: { __TSR_key: key, __TSR_index: 0 } };
}

describe('a move that stays put', () => {
  it('is not the first one, which comes from nowhere', () => {
    expect(staysPut({ toLocation: place('a') })).toBe(false);
  });

  it('is one to the entry it is on', () => {
    expect(staysPut({ fromLocation: place('a'), toLocation: place('a') })).toBe(true);
  });

  it('is one that starts or ends a selection', () => {
    const plain = place('a');
    const selecting = place('b', { selecting: true });

    expect(staysPut({ fromLocation: plain, toLocation: selecting })).toBe(true);
    expect(staysPut({ fromLocation: selecting, toLocation: plain })).toBe(true);
  });

  it('is not one to another entry of the same path', () => {
    expect(staysPut({ fromLocation: place('a'), toLocation: place('b') })).toBe(false);
  });

  it('is not one to another path', () => {
    const selecting = place('b', { selecting: true });

    expect(staysPut({ fromLocation: selecting, toLocation: place('c', {}, '/settings') })).toBe(
      false,
    );
  });
});
