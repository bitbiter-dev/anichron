import type { RegisteredRouter } from '@tanstack/react-router';
import { storySearch } from './day';

interface StoryDetails {
  turning: () => boolean;
  openDetails: () => void;
  closeDetails: () => void;
}

function nothing() {
  return undefined;
}

export function createFramesEntry(
  router: RegisteredRouter,
  date: string,
  year: number,
  story: StoryDetails,
  coverBurst: () => string | undefined,
) {
  const { back } = router.options.context;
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

  return {
    sync() {
      const burst = shown();
      if (burst === undefined) closed();
      else if (burst === coverBurst()) story.openDetails();
      else void router.navigate({ ...storyAt(), replace: true });
    },
    open() {
      if (!story.turning()) void router.navigate(storyAt(coverBurst()));
    },
    close(after: () => void = nothing) {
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
