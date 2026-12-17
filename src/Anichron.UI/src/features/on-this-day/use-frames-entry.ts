import { type RegisteredRouter, useRouter } from '@tanstack/react-router';
import { useCallback, useState, useSyncExternalStore } from 'react';
import type { Memory } from '../../api/memories';
import { burstIdOf } from './burst';
import { storySearch } from './day';

type Router = RegisteredRouter;

interface StoryDetails {
  openDetails: () => void;
  closeDetails: () => void;
}

function nothing() {
  return undefined;
}

function createFramesEntry(router: Router, date: string, year: number, story: StoryDetails) {
  const { back } = router.options.context;
  let pushed: string | undefined;
  let closing: (() => void)[] | null = null;
  const shown = () => storySearch(router.state.location.search).burst;
  const storyAt = (burst?: string) =>
    ({ to: '/day/$date', params: { date }, search: burst ? { year, burst } : { year } }) as const;

  function closed() {
    story.closeDetails();
    const waiting = closing ?? [];
    closing = null;
    for (const after of waiting) after();
  }

  function sync(coverBurst: string | undefined) {
    const burst = shown();
    if (burst === undefined) closed();
    else if (burst === pushed && burst === coverBurst) story.openDetails();
    else void router.navigate({ ...storyAt(), replace: true });
  }

  return {
    shown,
    subscribe(coverBurst: string | undefined, listener: () => void) {
      sync(coverBurst);
      return router.subscribe('onResolved', () => {
        sync(coverBurst);
        listener();
      });
    },
    open(cover: Memory) {
      pushed = burstIdOf(cover);
      void router.navigate(storyAt(pushed));
    },
    close(after: () => void) {
      if (shown() === undefined) {
        after();
        return;
      }
      if (closing) {
        closing.push(after);
        return;
      }
      closing = [after];
      back.to(`/day/${date}`, router.buildLocation(storyAt()).href);
    },
  };
}

export function useFramesEntry(
  date: string,
  year: number,
  cover: Memory,
  story: StoryDetails & { turning: boolean },
) {
  const router = useRouter();
  const [entry] = useState(() => createFramesEntry(router, date, year, story));
  const coverBurst = cover.burst?.burstId;
  const listening = useCallback(
    (listener: () => void) => entry.subscribe(coverBurst, listener),
    [entry, coverBurst],
  );
  useSyncExternalStore(listening, entry.shown);
  return {
    open: () => {
      if (!story.turning) entry.open(cover);
    },
    close: (after: () => void = nothing) => {
      entry.close(after);
    },
  };
}
