import type { HistoryLocation, RouterHistory } from '@tanstack/react-router';
import type { Claim, Downloads } from '../../api/media';
import { createChanges } from '../../shared/listen';
import type { Box, Size } from '../../shared/pop';

export interface Tap {
  date: string;
  year: number;
  image: string | null;
  box: Box;
  picture: Size;
  pops: boolean;
  measure: () => Box | null;
}

export interface Picture {
  url: string | null;
  size: Size | null;
}

export interface Leaving {
  measure: () => Box;
  picture: () => Picture;
}

export interface Closing {
  from: Box;
  to?: Tap;
  image: string | null;
  picture: Size;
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
  let held: Box | undefined;
  let landed: Tap | undefined;

  function same(tap: Tap | undefined, date: string, year: number) {
    return tap?.date === date && tap.year === year ? tap : undefined;
  }

  function tapFor(date: string, year: number) {
    return same(phase?.tap, date, year);
  }

  function poppedOut() {
    if (phase?.name === 'closing') return phase.to;
    return phase?.name === 'open' ? phase.tap : undefined;
  }

  function become(next?: Phase, kept?: Claim) {
    claim?.withdraw();
    claim = kept;
    phase = next;
    changes.notify();
  }

  function close(from: Box, { tap, leaving: { picture } }: Open) {
    const { url, size } = picture();
    const image = downloads.sourceOf(url);
    let kept: Claim | undefined;
    if (image) {
      // Stryker disable next-line StringLiteral
      kept = downloads.claim('background');
      // Stryker disable next-line StringLiteral
      kept.keep([{ url: url as string, kind: 'picture' }]);
    }
    const shape = size ?? { width: from.width, height: from.height };
    become({ name: 'closing', from, to: tap, image, picture: shape }, kept);
  }

  function stays(pathname: string) {
    return phase?.name === 'closing' ? pathname === '/' : pathname.startsWith('/day/');
  }

  function moved({ pathname }: HistoryLocation) {
    const pulled = held;
    held = undefined;
    if (phase?.name === 'open' && pathname === '/') close(pulled ?? phase.leaving.measure(), phase);
    else if (!stays(pathname)) {
      landed = undefined;
      become();
    }
  }

  history.subscribe(({ location }) => {
    moved(location);
  });

  return {
    subscribe: changes.subscribe,
    tap: (tap: Tap) => {
      landed = undefined;
      become({ name: 'tapped', tap });
    },
    entrance: (date: string, year: number) => tapFor(date, year),
    awaiting: (date: string, year: number) =>
      phase?.name === 'tapped' && tapFor(date, year) !== undefined,
    away: (date: string, year: number) => same(poppedOut(), date, year)?.pops ?? false,
    landing: (date: string, year: number) => same(landed, date, year) !== undefined,
    show: (date: string, year: number, leaving: Leaving) => {
      become({ name: 'open', tap: tapFor(date, year), leaving });
    },
    failed: () => {
      become();
    },
    hold: () => {
      if (phase?.name === 'open') held = phase.leaving.measure();
    },
    closing: () => (phase?.name === 'closing' ? phase : undefined),
    shrunk: () => {
      const out = poppedOut();
      landed = out?.pops ? out : undefined;
      become();
    },
  };
}
