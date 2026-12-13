import { describe, expect, it } from 'vitest';
import { takenOf } from './hidden';

const item = (taken: { year: number; month: number; day: number } | null) =>
  ({ taken }) as Parameters<typeof takenOf>[0];

describe('takenOf', () => {
  it('is the day a memory was taken', () => {
    expect(takenOf(item({ year: 2019, month: 11, day: 12 }))).toEqual(
      new Date(Date.UTC(2019, 10, 12)),
    );
  });

  it('is undated for a memory without a date', () => {
    expect(takenOf(item(null))).toBeNull();
  });
});
