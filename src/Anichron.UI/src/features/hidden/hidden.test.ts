import { describe, expect, it } from 'vitest';
import { memory } from '../../test/handlers/flashbacks';
import { takenOf } from './hidden';

const dated = { month: 11, day: 12 };

describe('takenOf', () => {
  it('is the day a memory was taken', () => {
    expect(takenOf(memory('m', 2019, dated))).toEqual(new Date(Date.UTC(2019, 10, 12)));
  });

  it.each([
    ['year', { ...dated, year: null }],
    ['month', { ...dated, month: null }],
    ['day', { ...dated, day: null }],
  ])('is undated for a memory without its %s', (_part, date) => {
    expect(takenOf(memory('m', 2019, date))).toBeNull();
  });
});
