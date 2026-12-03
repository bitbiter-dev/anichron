import { expect, it, vi } from 'vitest';
import { createChanges } from '../../shared/listen';
import { keptArrivals } from './today-card';

it('stops hearing downloads once unsubscribed', () => {
  const changes = createChanges();
  const claim = { keep: vi.fn(), withdraw: vi.fn() };
  const listener = vi.fn();
  const stop = keptArrivals(changes, claim, [], false)(listener);

  stop();
  changes.notify();

  expect(listener).not.toHaveBeenCalled();
});
