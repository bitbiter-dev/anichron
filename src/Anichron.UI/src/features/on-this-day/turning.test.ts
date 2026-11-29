import { expect, it, vi } from 'vitest';
import { createChanges } from '../../shared/listen';
import { advance } from '../../test/time';
import { createTurning } from './turning';

it('leaves no timer and no listener once nobody listens, and no download turns it', async () => {
  const sources = new Map<string, string>();
  const changes = createChanges();
  let listening = 0;
  const turning = createTurning(['older'], {
    sourceOf: (url) => (url === null ? null : (sources.get(url) ?? null)),
    failed: () => false,
    subscribe: (listener) => {
      listening++;
      const stop = changes.subscribe(listener);
      return () => {
        listening--;
        stop();
      };
    },
  });
  const listener = vi.fn();
  const others = vi.getTimerCount();
  const stop = turning.subscribe(listener);
  turning.standStill(false);
  expect(vi.getTimerCount()).toBe(others + 1);

  stop();
  expect(vi.getTimerCount()).toBe(others);
  sources.set('older', 'blob:older');
  changes.notify();
  await advance(4000);

  expect(listening).toBe(0);
  expect(turning.shown()).toBe(0);
  expect(listener).not.toHaveBeenCalled();
});
