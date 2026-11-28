import { expect, it, vi } from 'vitest';
import { becomes } from '../test/visibility';
import { createLater } from './later';

it('stops listening once its subscriber unsubscribes', () => {
  const later = createLater();
  const listener = vi.fn();
  const stop = later.subscribe(listener);

  stop();
  later.postpone();
  becomes('hidden');
  becomes('visible');

  expect(listener).not.toHaveBeenCalled();
  expect(later.postponed()).toBe(true);
});
