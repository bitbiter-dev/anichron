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
  to: Tap | null;
  image: string | null;
}

interface Phase {
  name: 'idle' | 'tapped' | 'open' | 'closing';
  tap: Tap | null;
  leaving?: Leaving;
  closing: Closing | null;
  claim?: Claim;
}

export type Transitions = ReturnType<typeof createTransitions>;

function idle(): Phase {
  return { name: 'idle', tap: null, closing: null };
}

export function createTransitions(history: RouterHistory, downloads: Downloads) {
  const changes = createChanges();
  let phase = idle();
  let held: Placed | undefined;

  const matches = (date: string, year: number) =>
    phase.tap?.date === date && phase.tap.year === year;

  function become(next: Phase) {
    phase.claim?.withdraw();
    phase = next;
    changes.notify();
  }

  function close(tap: Tap | null, from: Placed, { picture }: Leaving) {
    const url = picture();
    const image = downloads.sourceOf(url);
    let claim: Claim | undefined;
    if (image) {
      claim = downloads.claim('background');
      claim.keep([{ url: url as string, kind: 'picture' }]);
    }
    become({ name: 'closing', tap: null, closing: { from, to: tap, image }, claim });
  }

  function stays(pathname: string) {
    return phase.name === 'closing' ? pathname === '/' : pathname.startsWith('/day/');
  }

  function moved({ pathname }: HistoryLocation) {
    const pulled = held;
    held = undefined;
    const leaving = phase.leaving as Leaving;
    if (phase.name === 'open' && pathname === '/')
      close(phase.tap, pulled ?? leaving.measure(), leaving);
    else if (!stays(pathname)) become(idle());
  }

  history.subscribe(({ location }) => {
    moved(location);
  });

  return {
    subscribe: changes.subscribe,
    tap: (tap: Tap) => {
      become({ name: 'tapped', tap, closing: null });
    },
    entrance: (date: string, year: number) => (matches(date, year) ? phase.tap : null),
    awaiting: (date: string, year: number) => phase.name === 'tapped' && matches(date, year),
    show: (date: string, year: number, leaving: Leaving) => {
      const tap = matches(date, year) ? phase.tap : null;
      become({ name: 'open', tap, leaving, closing: null });
    },
    failed: () => {
      become(idle());
    },
    hold: () => {
      held = (phase.leaving as Leaving).measure();
    },
    drop: () => {
      held = undefined;
    },
    closing: () => phase.closing,
    landed: () => {
      become(idle());
    },
  };
}
