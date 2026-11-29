import { useRouter } from '@tanstack/react-router';
import { useLayoutEffect, useState, useSyncExternalStore } from 'react';
import type { MemoryMedia } from '../api/memories';
import type { Wanted } from '../api/media';
import { blurhashOf } from './blurhash';
import { type BrowsingState, createBrowsing } from './browsing';
import { shownSource } from './media';
import { kindOf, loadView, memoryKind, soundLabel } from './memory-kinds';
import { circleOf, videoShown } from './playback';
import { createVideoPlayer } from './video';
import { listenToInput } from './viewer';

function wantedOf({ index, kind }: BrowsingState, memories: readonly MemoryMedia[]): Wanted {
  const current = memories[index] as MemoryMedia;
  const previews = [current, memories[index - 1], memories[index + 1]].flatMap((memory) =>
    memory?.proxies.preview ? [{ url: memory.proxies.preview, kind: 'picture' as const }] : [],
  );
  const live = memoryKind(kind).video?.live ? current.livePhotoVideoUrl : null;
  return [...previews, ...(live ? [{ url: live, kind: 'video' as const }] : [])];
}

interface BrowsingOptions {
  keepsDownloads?: boolean;
}

export function useBrowsing(
  memories: readonly MemoryMedia[],
  start: number,
  close: () => void,
  { keepsDownloads = true }: BrowsingOptions = {},
) {
  const { media } = useRouter().options.context.api;
  const { downloads } = media;
  const [{ browsing, player, subscribe }] = useState(() => {
    const browsing = createBrowsing(
      memories,
      start,
      close,
      ({ proxies }) => downloads.sourceOf(proxies.preview) !== null,
    );
    const memoryOf = ({ index }: BrowsingState) => browsing.memories()[index] as MemoryMedia;
    const player = createVideoPlayer(browsing, memoryOf, media.renewOnce, downloads);
    const keep = () => {
      if (keepsDownloads) downloads.keep(wantedOf(browsing.state(), browsing.memories()));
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
        if (keepsDownloads) downloads.clear();
      };
    };
    return { browsing, player, subscribe };
  });
  const state = useSyncExternalStore(subscribe, browsing.state);
  const arrived = useSyncExternalStore(downloads.subscribe, downloads.snapshot);
  useLayoutEffect(() => {
    browsing.list(memories);
  });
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
