import { useRouter } from '@tanstack/react-router';
import { useSyncExternalStore } from 'react';
import { selectionEntry } from './selection-entry';

export type BackTo = (path: string) => void;

export function useSelectionEntry() {
  const { history } = useRouter();
  const current = () => selectionEntry(history.location);
  const entry = useSyncExternalStore(history.subscribe, current);
  const selecting = entry !== undefined;
  const holds = () => selecting && current() === entry;
  return {
    selecting,
    underway: () => current() !== undefined,
    holds,
    start: () => {
      history.push(`${history.location.pathname}?selecting=true`, { overScreen: true });
    },
    end: (backTo: BackTo) => {
      if (holds()) backTo(history.location.pathname);
    },
  };
}
