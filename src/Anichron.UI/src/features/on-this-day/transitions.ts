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

interface Phase {
  name?: 'tapped' | 'open' | 'closing';
  tap?: Tap;
  leaving?: Leaving;
  closing?: Closing;
  claim?: Claim;
}

export type Transitions = ReturnType<typeof createTransitions>;

export function createTransitions(history: RouterHistory, downloads: Downloads) {
  const changes = createChanges();
  let phase: Phase = {};
  let held: Placed | undefined;

  const matches = (date: string, year: number) =>
    phase.tap?.date === date && phase.tap.year === year;

  function become(next: Phase) {
    phase.claim?.withdraw();
    phase = next;
    changes.notify();
  }

  function close(from: Placed, { picture }: Leaving) {
    const url = picture();
    const image = downloads.sourceOf(url);
    let claim: Claim | undefined;
    if (image) {
      // Stryker disable next-line StringLiteral
      claim = downloads.claim('background');
      // Stryker disable next-line StringLiteral
      claim.keep([{ url: url as string, kind: 'picture' }]);
    }
    become({ name: 'closing', closing: { from, to: phase.tap, image }, claim });
  }

  function stays(pathname: string) {
    return phase.name === 'closing' ? pathname === '/' : pathname.startsWith('/day/');
  }

  function moved({ pathname }: HistoryLocation) {
    const pulled = held;
    held = undefined;
    const leaving = phase.leaving as Leaving;
    if (phase.name === 'open' && pathname === '/') close(pulled ?? leaving.measure(), leaving);
    else if (!stays(pathname)) become({});
  }

  history.subscribe(({ location }) => {
    moved(location);
  });

  return {
    subscribe: changes.subscribe,
    tap: (tap: Tap) => {
      become({ name: 'tapped', tap });
    },
    entrance: (date: string, year: number) => (matches(date, year) ? phase.tap : undefined),
    awaiting: (date: string, year: number) => phase.name === 'tapped' && matches(date, year),
    show: (date: string, year: number, leaving: Leaving) => {
      const tap = matches(date, year) ? phase.tap : undefined;
      become({ name: 'open', tap, leaving });
    },
    failed: () => {
      become({});
    },
    hold: () => {
      held = (phase.leaving as Leaving).measure();
    },
    drop: () => {
      held = undefined;
    },
    closing: () => phase.closing,
    landed: () => {
      become({});
    },
  };
}
