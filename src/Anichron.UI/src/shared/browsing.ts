import type { Wanted } from '../api/media';
import type { MemoryMedia } from '../api/memories';
import { kindOf, memoryKind } from './memory-kinds';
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

export type Browsing = Sequence &
  PlaybackEvents<BrowsingState> & {
    subscribe: (listener: () => void) => () => void;
    list: (memories: readonly MemoryMedia[]) => void;
    memories: () => readonly MemoryMedia[];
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
  let listened = false;
  const changes = createChanges();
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
    changes.notify();
    if (listened && playback.playing().resumed) playback.resumedClock.start();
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

  return {
    state: () => state,
    memories: () => listed,
    subscribe(listener) {
      const stop = changes.subscribe(listener);
      listened = true;
      if (playback.playing().resumed) playback.resumedClock.start();
      return () => {
        stop();
        listened = false;
        playback.resumedClock.stop();
      };
    },
    list(memories) {
      listed = memories;
      const memory = listed[clamped(place.index)];
      if (memory && memory.id !== place.id) show(clamped(place.index));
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
      if (!memoryKind(playback.playing().kind).pauses) return;
      if (ended) show(place.index);
      else playback.events.togglePause();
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
