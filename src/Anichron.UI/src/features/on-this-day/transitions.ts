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
  image: () => { url: string; source: string } | null;
}

export interface Closing {
  key: number;
  from: Placed;
  to: Tap | null;
  image: string | null;
}

type Phase =
  | { name: 'idle' }
  | { name: 'tapped'; tap: Tap }
  | { name: 'open'; tap: Tap | null }
  | { name: 'closing'; closing: Closing; claim?: Claim };

export type Transitions = ReturnType<typeof createTransitions>;

const story = /^\/day\/[^/]+$/;

export function createTransitions(history: RouterHistory, downloads: Downloads) {
  const changes = createChanges();
  let phase: Phase = { name: 'idle' };
  let leaving: Leaving | undefined;
  let held: Placed | undefined;
  let closings = 0;

  const matches = (tap: Tap | null, date: string, year: number) =>
    tap?.date === date && tap.year === year;

  function become(next: Phase) {
    if (phase.name === 'closing') phase.claim?.withdraw();
    phase = next;
    changes.notify();
  }

  function close(tap: Tap | null, from: Placed, picture: ReturnType<Leaving['image']>) {
    let claim: Claim | undefined;
    if (picture) {
      claim = downloads.claim('background');
      claim.keep([{ url: picture.url, kind: 'picture' }]);
    }
    closings++;
    const closing = { key: closings, from, to: tap, image: picture?.source ?? null };
    become({ name: 'closing', closing, claim });
  }

  const stays = (pathname: string) =>
    phase.name === 'idle' || (phase.name === 'closing' ? pathname === '/' : story.test(pathname));

  function moved({ pathname }: HistoryLocation) {
    const pulled = held;
    held = undefined;
    if (phase.name === 'open' && leaving && pathname === '/')
      close(phase.tap, pulled ?? leaving.measure(), leaving.image());
    else if (!stays(pathname)) become({ name: 'idle' });
  }

  history.subscribe(({ location }) => {
    moved(location);
  });

  return {
    subscribe: changes.subscribe,
    tap: (tap: Tap) => {
      become({ name: 'tapped', tap });
    },
    entrance: (date: string, year: number) => {
      const tap = phase.name === 'tapped' || phase.name === 'open' ? phase.tap : null;
      return matches(tap, date, year) ? tap : null;
    },
    awaiting: (date: string, year: number) =>
      phase.name === 'tapped' && matches(phase.tap, date, year),
    show: (date: string, year: number, shown: Leaving) => {
      leaving = shown;
      if (phase.name === 'tapped' && matches(phase.tap, date, year))
        become({ name: 'open', tap: phase.tap });
      else if (phase.name === 'idle') become({ name: 'open', tap: null });
      return () => {
        if (leaving === shown) leaving = undefined;
      };
    },
    failed: () => {
      if (phase.name === 'tapped') become({ name: 'idle' });
    },
    hold: () => {
      held = leaving?.measure();
    },
    drop: () => {
      held = undefined;
    },
    closing: () => (phase.name === 'closing' ? phase.closing : null),
    landed: (key: number) => {
      if (phase.name === 'closing' && phase.closing.key === key) become({ name: 'idle' });
    },
  };
}
