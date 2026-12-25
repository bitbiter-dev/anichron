import { QueryClient } from '@tanstack/react-query';
import { expect, it } from 'vitest';
import type { Following } from '../../../api/admin/work-items';
import { createStream } from './stream';

it('aborts its stream, stops reconnecting and tells no one once unsubscribed', () => {
  const signals: AbortSignal[] = [];
  let following: Following | undefined;
  const stream = createStream(
    {
      follow: (_from, signal, received) => {
        signals.push(signal);
        following = received;
        return Promise.resolve();
      },
    },
    new QueryClient(),
  );
  let told = 0;
  const stop = stream.subscribe('cursor', () => {
    told += 1;
  });
  following?.reconnecting(true);
  const toldBefore = told;

  stop();

  expect(signals).toHaveLength(1);
  expect(signals[0]?.aborted).toBe(true);
  expect(stream.state()).toEqual({ reconnecting: false, gone: false });
  expect(told).toBe(toldBefore);
});
