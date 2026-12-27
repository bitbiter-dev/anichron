import type { RouterHistory } from '@tanstack/react-router';
import { selectionEntry } from './selection-entry';

export function createSelectionPeriods(history: RouterHistory) {
  let entry: string | undefined;
  let period: object | undefined;
  return () => {
    const now = selectionEntry(history.location);
    if (now !== entry) period = now === undefined ? undefined : {};
    entry = now;
    return period;
  };
}
