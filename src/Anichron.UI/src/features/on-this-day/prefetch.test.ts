import { QueryClient } from '@tanstack/react-query';
import { expect, it, vi } from 'vitest';
import { keepSynced } from './prefetch';

it('syncs at once, on every cache event, and no more once stopped', () => {
  const client = new QueryClient();
  const sync = vi.fn();

  const stop = keepSynced(client.getQueryCache(), sync);
  expect(sync).toHaveBeenCalledOnce();

  client.setQueryData(['a'], 1);
  const events = sync.mock.calls.length;
  expect(events).toBeGreaterThan(1);

  stop();
  client.setQueryData(['b'], 1);
  expect(sync).toHaveBeenCalledTimes(events);
});
