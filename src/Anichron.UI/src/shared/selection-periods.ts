import type { RouterHistory } from '@tanstack/react-router';
import { selectionEntry } from './selection-entry';

export function createSelectionPeriods(history: RouterHistory) {
  let entry = selectionEntry(history.location);
  let period = 0;
  return () => {
    const now = selectionEntry(history.location);
    if (now !== entry) period++;
    entry = now;
    return now === undefined ? undefined : period;
  };
}
