import { expect, it } from 'vitest';
import { storySearch } from './day';

const burstId = '0199a1b2-c3d4-7e5f-8a9b-0000000e2025';

it('reads the story year from the search', () => {
  expect(storySearch({ year: 2023 })).toEqual({ year: 2023 });
});

it('reads the open burst from the search', () => {
  expect(storySearch({ year: 2023, burst: burstId })).toEqual({ year: 2023, burst: burstId });
});

it('drops a burst that is no id', () => {
  expect(storySearch({ year: 2023, burst: 'frames' })).toStrictEqual({ year: 2023 });
});
