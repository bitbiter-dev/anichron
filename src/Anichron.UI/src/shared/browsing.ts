import type { Wanted } from '../api/media';
import type { MemoryMedia } from '../api/memories';
import { kindOf, type Load, memoryKind } from './memory-kinds';
import { createChanges } from './listen';
import { createClock, type LivePlay, type Playback, type PlaybackEvents, still } from './playback';
import type { Sequence } from './viewer';

const resumedMilliseconds = 250;

interface Position {
  index: number;
  id: string;
  kind: Playback['kind'];
  load: Load;
  visit: number;
  playId: number;
  play: LivePlay;
  canPlay: boolean;
  buffering: boolean;
}

export interface BrowsingState extends Playback, Position {
  paused: boolean;
  held: boolean;
  ended: boolean;
  resumed: boolean;
}

export type Browsing = Sequence &
  PlaybackEvents<BrowsingState> & {
    subscribe: (listener: () => void) => () => void;
    list: (memories: readonly MemoryMedia[], listener: () => void) => () => void;
    memories: () => readonly MemoryMedia[];
    mediaReady: (visit: number) => void;
    togglePause: () => void;
    replay: () => void;
  };

export function wantedOf({ index, kind }: BrowsingState, memories: readonly MemoryMedia[]): Wanted {
  const current = memories[index] as MemoryMedia;
  const previews = [current, memories[index - 1], memories[index + 1]].flatMap((memory) =>
    memory?.proxies.preview ? [{ url: memory.proxies.preview, kind: 'picture' as const }] : [],
  );
  const live = memoryKind(kind).video?.live ? current.livePhotoVideoUrl : null;
  return [...previews, ...(live ? [{ url: live, kind: 'video' as const }] : [])];
}

export function createBrowsing(
  memories: readonly MemoryMedia[],
  start: number,
  close: () => void,
  decoded: (memory: MemoryMedia) => boolean,
  moved?: (index: number) => void,
): Browsing {
  let listed = memories;
  let visits = 0;
  const clamped = (index: number) => Math.max(0, Math.min(index, listed.length - 1));
  const at = (index: number): Position => {
    const memory = listed[index] as MemoryMedia;
    const kind = kindOf(memory);
    // Stryker disable next-line UpdateOperator
    const visit = ++visits;
    return {
      index,
      id: memory.id,
      kind,
      load: memoryKind(kind).firstLoad(decoded(memory)),
      visit,
      playId: visit,
      play: still(),
      canPlay: false,
      buffering: false,
    };
  };
  let position = at(clamped(start));
  let paused = false;
  let held = false;
  let dragging = false;
  let ended = false;
  let muted = true;
  let resumed = false;
  let state = stateOf();
  let notify: (() => void) | undefined;
  const listings = createChanges();
  const resumedClock = createClock(() => {
    update(() => {
      resumed = false;
    });
  });

  function stateOf(): BrowsingState {
    return {
      ...position,
      paused,
      held,
      ended,
      resumed,
      muted,
      playsMedia: !paused && !held && !ended,
    };
  }

  function update(change: () => void) {
    resumedClock.stop();
    change();
    state = stateOf();
    notify?.();
    listings.notify();
    if (notify && resumed) resumedClock.start();
  }

  function show(index: number) {
    moved?.(index);
    update(() => {
      position = at(index);
      paused = false;
      ended = false;
      resumed = false;
    });
  }

  function settle(visit: number, load: Load, from: readonly Load[] = ['loading']) {
    if (visit === position.visit && from.includes(position.load))
      update(() => {
        position = { ...position, load, buffering: false };
      });
  }

  function buffer(visit: number, buffering: boolean) {
    if (visit === position.visit && position.load === 'shown')
      update(() => {
        position = { ...position, buffering };
      });
  }

  function togglePause() {
    update(() => {
      paused = !paused;
      resumed = !paused;
      resumedClock.set(resumedMilliseconds);
    });
  }

  const steps = {
    previous: () => position.index > 0,
    next: () => position.index < listed.length - 1,
  };

  return {
    state: () => state,
    memories: () => listed,
    subscribe(listener) {
      notify = listener;
      return () => {
        notify = undefined;
        resumedClock.stop();
      };
    },
    list(memories, listener) {
      const stop = listings.subscribe(listener);
      listed = memories;
      const memory = listed[clamped(position.index)];
      if (memory && memory.id !== position.id) show(clamped(position.index));
      return stop;
    },
    has: (step) => steps[step](),
    keysBlocked: () => false,
    previous() {
      if (steps.previous()) show(position.index - 1);
    },
    next() {
      if (steps.next()) show(position.index + 1);
    },
    middle() {
      if (position.kind !== 'video') return;
      if (ended) show(position.index);
      else togglePause();
    },
    hold() {
      if (dragging) return;
      update(() => {
        held = true;
      });
    },
    release() {
      update(() => {
        held = false;
      });
    },
    drag() {
      dragging = true;
      update(() => {
        held = false;
      });
    },
    dragEnd() {
      dragging = false;
    },
    close,
    toggleSound() {
      if (memoryKind(position.kind).sound)
        update(() => {
          muted = !muted;
        });
    },
    togglePause,
    replay() {
      if (position.kind === 'live' && position.load === 'shown')
        update(() => {
          position = { ...position, play: { state: 'loading', by: 'button' }, playId: ++visits };
        });
    },
    mediaReady(visit) {
      settle(visit, 'shown');
    },
    mediaCanPlay() {
      update(() => {
        position = { ...position, canPlay: true };
      });
    },
    mediaPlaying(visit) {
      settle(visit, 'shown');
      buffer(visit, false);
    },
    mediaWaiting(visit) {
      buffer(visit, true);
    },
    mediaEnded(visit) {
      if (visit === position.visit)
        update(() => {
          ended = true;
        });
    },
    mediaFailed(visit) {
      settle(visit, 'failed', ['loading', 'shown']);
    },
    livePlaying() {
      const { play } = position;
      if (play.state !== 'still')
        update(() => {
          position = { ...position, play: { ...play, state: 'playing' } };
        });
    },
    liveEnded() {
      update(() => {
        position = { ...position, play: still() };
      });
    },
  };
}
