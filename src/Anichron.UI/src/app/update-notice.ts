import { useMatch, useRouter } from '@tanstack/react-router';
import { useState, useSyncExternalStore } from 'react';
import { createLater } from './later';

export function useUpdateNotice() {
  const { updates } = useRouter().options.context;
  const waiting = useSyncExternalStore(updates.subscribe, updates.waiting);
  const story = useMatch({ from: '/signed-in/shell/on-this-day/day/$date', shouldThrow: false });
  const [later] = useState(createLater);
  const postponed = useSyncExternalStore(later.subscribe, later.postponed);
  if (!waiting || story || postponed) return undefined;
  return { reload: updates.reload, later: later.postpone };
}
