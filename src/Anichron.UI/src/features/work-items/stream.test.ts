import { QueryClient } from '@tanstack/react-query';
import { expect, it } from 'vitest';
import type { Following } from '../../api/work-items';
import { createStream } from './stream';

it('aborts its stream and stops reconnecting once unsubscribed', () => {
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
  const stop = stream.subscribe('cursor', () => undefined);
  following?.reconnecting(true);

  stop();

  expect(signals).toHaveLength(1);
  expect(signals[0]?.aborted).toBe(true);
  expect(stream.state()).toEqual({ reconnecting: false, gone: false });
});
