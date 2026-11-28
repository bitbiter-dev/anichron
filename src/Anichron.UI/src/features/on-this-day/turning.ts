import type { Downloads } from '../../api/media';
import { createChanges } from '../../shared/listen';

const turnMilliseconds = 4000;

type Arrivals = Pick<Downloads, 'sourceOf' | 'failed' | 'subscribe'>;

export function createTurning(others: readonly string[], downloads: Arrivals) {
  const changes = createChanges();
  const leftOut = new Set<number>();
  let shown = 0;
  let turnDue: boolean | undefined;
  let timer: ReturnType<typeof setTimeout> | undefined;

  const after = (place: number) => (place + 1) % (others.length + 1);
  const urlAt = (place: number) => others[place - 1] as string;

  function next() {
    let place = after(shown);
    while (leftOut.has(place)) place = after(place);
    return place;
  }

  function wait() {
    timer = setTimeout(() => {
      turnDue = true;
      turn();
    }, turnMilliseconds);
  }

  function turn() {
    if (!turnDue) return;
    for (let place = next(); place !== shown; place = next()) {
      if (place === 0 || downloads.sourceOf(urlAt(place)) !== null) {
        shown = place;
        turnDue = false;
        changes.notify();
        wait();
        return;
      }
      if (!downloads.failed(urlAt(place))) return;
      leftOut.add(place);
    }
  }

  function standStill(still: boolean) {
    clearTimeout(timer);
    turnDue = false;
    if (!still) wait();
  }

  return {
    shown: () => shown,
    standStill,
    subscribe: (listener: () => void) => {
      const stops = [changes.subscribe(listener), downloads.subscribe(turn)];
      // Stryker disable all
      return () => {
        for (const stop of stops) stop();
        standStill(true);
      };
      // Stryker restore all
    },
  };
}
