const clearAfterMs = 600;

export interface YearTransitionTracker {
  subscribe(listener: () => void): () => void;
  snapshot(): number | null;
  sync(year: number): void;
}

export function createYearTransitionTracker(): YearTransitionTracker {
  let transitionYear: number | null = null;
  let prevYear: number | null = null;
  let clearTimer: ReturnType<typeof setTimeout> | undefined;
  let notify: (() => void) | undefined;

  return {
    subscribe(listener) {
      notify = listener;
      return () => {
        notify = undefined;
        clearTimeout(clearTimer);
      };
    },
    snapshot: () => transitionYear,
    sync(year) {
      if (prevYear !== null && prevYear !== year) {
        clearTimeout(clearTimer);
        transitionYear = year;
        notify?.();
        clearTimer = setTimeout(() => {
          transitionYear = null;
          notify?.();
        }, clearAfterMs);
      }
      prevYear = year;
    },
  };
}
