import { useState, useSyncExternalStore } from 'react';
import { createCountdown } from './countdown';

export function useCountdown(initialSeconds: number) {
  const [countdown] = useState(() => createCountdown(initialSeconds));
  const remaining = useSyncExternalStore(countdown.subscribe, countdown.remaining);
  return { remaining, start: countdown.start };
}
