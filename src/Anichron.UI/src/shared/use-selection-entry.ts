import { useRouter } from '@tanstack/react-router';
import { useState, useSyncExternalStore } from 'react';
import { selectingHref } from './selection-entry';
import { createSelectionPeriods } from './selection-periods';

export type BackTo = (path: string) => void;

export function useSelectionEntry() {
  const { history } = useRouter();
  const [current] = useState(() => createSelectionPeriods(history));
  const period = useSyncExternalStore(history.subscribe, current);
  const selecting = period !== undefined;
  const sameIsOn = () => selecting && current() === period;
  return {
    selecting,
    isOn: () => current() !== undefined,
    sameIsOn,
    start: () => {
      history.push(selectingHref(history.location.pathname), { overScreen: true });
    },
    end: (backTo: BackTo) => {
      if (sameIsOn()) backTo(history.location.pathname);
    },
  };
}
