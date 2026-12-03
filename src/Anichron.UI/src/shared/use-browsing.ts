import { useRouter } from '@tanstack/react-router';
import { useState, useSyncExternalStore } from 'react';
import type { MemoryMedia } from '../api/memories';
import { blurhashOf } from './blurhash';
import { type BrowsingState, createBrowsing, wantedOf } from './browsing';
import { shownSource } from './media';
import { kindOf, loadView, memoryKind, soundLabel } from './memory-kinds';
import { circleOf, videoShown } from './playback';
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
  const [{ browsing, player, subscribe }] = useState(() => {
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
    const subscribe = (listener: () => void) => {
      const stops = [
        listenToInput(browsing),
        browsing.subscribe(() => {
          keep();
          player.sync();
          listener();
        }),
        downloads.subscribe(player.sync),
      ];
      keep();
      return () => {
        for (const stop of stops) stop();
        if (keepsClaim) keepsClaim.claim.withdraw();
      };
    };
    return { browsing, player, subscribe };
  });
  const state = useSyncExternalStore(subscribe, browsing.state);
  const arrived = useSyncExternalStore(downloads.subscribe, downloads.snapshot);
  useSyncExternalStore((listener) => browsing.list(memories, listener), browsing.state);
  const index = Math.min(state.index, memories.length - 1);
  const memory = memories[index] as MemoryMedia;
  const kind = memoryKind(state.kind);
  const sourceOf = (url: string | null) =>
    url && shownSource({ sourceOf: arrived.sourceOf, failed: downloads.failed }, url);
  const stillAt = (at: number) => {
    const neighbour = memories[at];
    if (!neighbour) return null;
    const src = sourceOf(neighbour.proxies.preview);
    return {
      key: neighbour.id,
      name: memoryKind(kindOf(neighbour)).name(neighbour),
      blurhash: src ? null : blurhashOf(neighbour),
      src,
    };
  };
  const { blurhash, failed, liveButton } = loadView(kind, memory, state.load);
  return {
    index,
    name: kind.name(memory),
    pause:
      state.kind === 'video'
        ? {
            label: state.paused ? ('viewer.play' as const) : ('viewer.pause' as const),
            toggle: browsing.togglePause,
          }
        : null,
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
      video: { events: player.events, shown: videoShown(state, memory), next: null },
      failed,
      live: {
        shown: liveButton,
        state: state.playsMedia ? state.play.state : 'still',
        play: browsing.replay,
      },
      sound: { shown: kind.sound, label: soundLabel(state.muted), toggle: browsing.toggleSound },
      controls: state.held ? 'hidden' : 'visible',
      circle: circleOf({ ...state, pauses: state.kind === 'video' }),
    },
  } as const;
}

export type BrowsingView = ReturnType<typeof useBrowsing>;
