import type { Wanted } from '../api/media';
import type { MemoryMedia } from '../api/memories';
import { type Kind, kindOf, memoryKind } from './memory-kinds';
import { createChanges } from './listen';
import {
  createPlayback,
  type Playback,
  type PlaybackEvents,
  type Playing,
  playsMediaOf,
} from './playback';
import type { Sequence } from './viewer';

interface Place {
  index: number;
  id: string;
}

export interface BrowsingState extends Playback, Playing, Place {
  held: boolean;
  ended: boolean;
}

interface KindInBrowsing {
  middle: 'pause' | 'none';
}

export function kindInBrowsing(kind: Kind): KindInBrowsing {
  const still: KindInBrowsing = { middle: 'none' };
  const kinds: Record<Kind, KindInBrowsing> = {
    unready: still,
    picture: still,
    video: { middle: 'pause' },
    live: still,
    burst: still,
  };
  return kinds[kind];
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
  const clamped = (index: number) => Math.max(0, Math.min(index, listed.length - 1));
  const memoryAt = (index: number) => listed[index] as MemoryMedia;
  const placeAt = (index: number): Place => ({ index, id: memoryAt(index).id });
  let place = placeAt(clamped(start));
  let held = false;
  let dragging = false;
  let ended = false;
  let notify: (() => void) | undefined;
  const listings = createChanges();
  const playback = createPlayback({
    start: place.index,
    update,
    kindAt: (index) => kindOf(memoryAt(index)),
    decoded: (index) => decoded(memoryAt(index)),
  });
  let state = stateOf();

  function stateOf(): BrowsingState {
    const playing = playback.playing();
    return {
      ...place,
      ...playing,
      held,
      ended,
      playsMedia: playsMediaOf({ ...playing, held, ended }),
    };
  }

  function update(change: () => void) {
    playback.resumedClock.stop();
    change();
    state = stateOf();
    notify?.();
    listings.notify();
    if (notify && playback.playing().resumed) playback.resumedClock.start();
  }

  function show(index: number) {
    moved?.(index);
    update(() => {
      place = placeAt(index);
      playback.enter(index);
      playback.unpause();
      ended = false;
    });
  }

  const steps = {
    previous: () => place.index > 0,
    next: () => place.index < listed.length - 1,
  };

  const middles = {
    pause: () => {
      if (ended) show(place.index);
      else playback.events.togglePause();
    },
    none: () => undefined,
  };

  return {
    state: () => state,
    memories: () => listed,
    subscribe(listener) {
      notify = listener;
      return () => {
        notify = undefined;
        playback.resumedClock.stop();
      };
    },
    list(memories, listener) {
      const stop = listings.subscribe(listener);
      listed = memories;
      const memory = listed[clamped(place.index)];
      if (memory && memory.id !== place.id) show(clamped(place.index));
      return stop;
    },
    has: (step) => steps[step](),
    keysBlocked: () => false,
    previous() {
      if (steps.previous()) show(place.index - 1);
    },
    next() {
      if (steps.next()) show(place.index + 1);
    },
    middle() {
      middles[kindInBrowsing(playback.playing().kind).middle]();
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
    ...playback.events,
    replay() {
      update(() => {
        playback.play('button');
      });
    },
    mediaEnded(visit) {
      if (visit === playback.playing().visit)
        update(() => {
          ended = true;
        });
    },
  };
}
