import { useRouter } from '@tanstack/react-router';
import { useCallback, useState, useSyncExternalStore } from 'react';
import type { MemoryMedia } from '../api/memories';
import { type BrowsingState, createBrowsing, wantedOf } from './browsing';
import { createFirstFinger } from './first-finger';
import { shownSource } from './media';
import { loadView, memoryKind, pauseLabel, soundLabel, stillOf } from './memory-kinds';
import { circleOf, liveOf, videoShown } from './playback';
import { createVideoPlayer } from './video';
import { listenToInput } from './viewer';

interface BrowsingOptions {
  keeps?: typeof wantedOf;
  onMove?: (index: number) => void;
}

export function useBrowsing(
  memories: readonly MemoryMedia[],
  start: number,
  close: () => void,
  { keeps, onMove }: BrowsingOptions = {},
) {
  const { media } = useRouter().options.context.api;
  const { downloads } = media;
  const [{ browsing, player, subscribe, subscribeToList }] = useState(() => {
    const browsing = createBrowsing(
      memories,
      start,
      close,
      ({ proxies }) => downloads.sourceOf(proxies.preview) !== null,
      onMove,
    );
    const memoryOf = ({ index }: BrowsingState) => browsing.memories()[index] as MemoryMedia;
    const player = createVideoPlayer(browsing, memoryOf, media.renewOnce, downloads);
    const keepsClaim =
      keeps !== undefined ? { keeps, claim: downloads.claim('viewer') } : undefined;
    const keep = () => {
      if (keepsClaim)
        keepsClaim.claim.keep(keepsClaim.keeps(browsing.state(), browsing.memories()));
    };
    const finger = createFirstFinger();
    const subscribe = (listener: () => void) => {
      const stops = [
        listenToInput(browsing, finger),
        browsing.subscribe(() => {
          keep();
          player.sync();
          listener();
        }),
        downloads.subscribe(player.sync),
      ];
      return () => {
        for (const stop of stops) stop();
        if (keepsClaim) keepsClaim.claim.withdraw();
      };
    };
    const subscribeToList = (listed: readonly MemoryMedia[]) => {
      browsing.list(listed);
      keep();
      return () => undefined;
    };
    return { browsing, player, subscribe, subscribeToList };
  });
  const listing = useCallback(() => subscribeToList(memories), [subscribeToList, memories]);
  const state = useSyncExternalStore(subscribe, browsing.state);
  useSyncExternalStore(listing, browsing.state);
  const arrived = useSyncExternalStore(downloads.subscribe, downloads.snapshot);
  const index = Math.min(state.index, memories.length - 1);
  const memory = memories[index] as MemoryMedia;
  const kind = memoryKind(state.kind);
  const sourceOf = (url: string | null) =>
    url && shownSource({ sourceOf: arrived.sourceOf, failed: downloads.failed }, url);
  const stillAt = (at: number) => {
    const neighbour = memories[at];
    if (!neighbour) return null;
    const { preview } = neighbour.proxies;
    return { ...stillOf(neighbour, arrived.sourceOf(preview)), src: sourceOf(preview) };
  };
  const { blurhash, failed, liveButton } = loadView(kind, memory, state.load);
  const { pauses } = kind;
  return {
    index,
    name: kind.name(memory),
    pause: pauses ? { label: pauseLabel(state.paused), toggle: browsing.togglePause } : null,
    viewer: {
      sequence: browsing,
      current: {
        key: state.visit,
        blurhash,
        image: kind.image(state.load),
        src: sourceOf(memory.proxies.preview),
        onDecoded: () => {
          browsing.mediaReady(state.visit);
        },
        onFailed: () => {
          browsing.mediaFailed(state.visit);
        },
      },
      neighbours: { previous: stillAt(index - 1), next: stillAt(index + 1) },
      beyond: { previous: stillAt(index - 2), next: stillAt(index + 2) },
      video: { events: player.events, shown: videoShown(state, memory), next: null },
      failed,
      live: {
        shown: liveButton,
        state: liveOf(state),
        play: browsing.replay,
      },
      sound: { shown: kind.sound, label: soundLabel(state.muted), toggle: browsing.toggleSound },
      controls: state.held ? 'hidden' : 'visible',
      circle: circleOf({ ...state, pauses }),
    },
  } as const;
}

export type BrowsingView = ReturnType<typeof useBrowsing>;
