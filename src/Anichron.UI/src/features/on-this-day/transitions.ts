import type { HistoryLocation, RouterHistory } from '@tanstack/react-router';
import type { Claim, Downloads } from '../../api/media';
import { createChanges } from '../../shared/listen';
import type { Placed } from './placement';

export interface Tap extends Placed {
  date: string;
  year: number;
  image: string | null;
}

export interface Leaving {
  measure: () => Placed;
  picture: () => string | null;
}

export interface Closing {
  from: Placed;
  to?: Tap;
  image: string | null;
}

interface Open {
  name: 'open';
  tap?: Tap;
  leaving: Leaving;
}

type Phase = { tap?: Tap } & (
  { name: 'tapped'; tap: Tap } | Open | ({ name: 'closing' } & Closing)
);

export type Transitions = ReturnType<typeof createTransitions>;

export function createTransitions(history: RouterHistory, downloads: Downloads) {
  const changes = createChanges();
  let phase: Phase | undefined;
  let claim: Claim | undefined;
  let held: Placed | undefined;

  function tapFor(date: string, year: number) {
    const tap = phase?.tap;
    return tap?.date === date && tap.year === year ? tap : undefined;
  }

  function become(next?: Phase, kept?: Claim) {
    claim?.withdraw();
    claim = kept;
    phase = next;
    changes.notify();
  }

  function close(from: Placed, { tap, leaving: { picture } }: Open) {
    const url = picture();
    const image = downloads.sourceOf(url);
    let kept: Claim | undefined;
    if (image) {
      // Stryker disable next-line StringLiteral
      kept = downloads.claim('background');
      // Stryker disable next-line StringLiteral
      kept.keep([{ url: url as string, kind: 'picture' }]);
    }
    become({ name: 'closing', from, to: tap, image }, kept);
  }

  function stays(pathname: string) {
    return phase?.name === 'closing' ? pathname === '/' : pathname.startsWith('/day/');
  }

  function moved({ pathname }: HistoryLocation) {
    const pulled = held;
    held = undefined;
    if (phase?.name === 'open' && pathname === '/') close(pulled ?? phase.leaving.measure(), phase);
    else if (!stays(pathname)) become();
  }

  history.subscribe(({ location }) => {
    moved(location);
  });

  return {
    subscribe: changes.subscribe,
    tap: (tap: Tap) => {
      become({ name: 'tapped', tap });
    },
    entrance: (date: string, year: number) => tapFor(date, year),
    awaiting: (date: string, year: number) =>
      phase?.name === 'tapped' && tapFor(date, year) !== undefined,
    show: (date: string, year: number, leaving: Leaving) => {
      become({ name: 'open', tap: tapFor(date, year), leaving });
    },
    failed: () => {
      become();
    },
    hold: () => {
      if (phase?.name === 'open') held = phase.leaving.measure();
    },
    drop: () => {
      held = undefined;
    },
    closing: () => (phase?.name === 'closing' ? phase : undefined),
    shrunk: () => {
      become();
    },
  };
}
