import { renderHook } from '@testing-library/react';
import { expect, it } from 'vitest';
import { useChangedSinceMount } from './changed';

it('stays changed once the value leaves the one it mounted with, even when it returns', () => {
  const { result, rerender } = renderHook(({ value }) => useChangedSinceMount(value), {
    initialProps: { value: 1 },
  });
  expect(result.current).toBe(false);

  rerender({ value: 1 });
  expect(result.current).toBe(false);

  rerender({ value: 2 });
  expect(result.current).toBe(true);

  rerender({ value: 1 });
  expect(result.current).toBe(true);
});
