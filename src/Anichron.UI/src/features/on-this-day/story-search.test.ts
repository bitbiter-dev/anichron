import { expect, it } from 'vitest';
import { storySearch } from './day';

it('reads the story year from the search', () => {
  expect(storySearch({ year: 2023 })).toEqual({ year: 2023 });
});
