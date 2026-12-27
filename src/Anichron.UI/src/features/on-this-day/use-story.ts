import { useRouter } from '@tanstack/react-router';
import { useState, useSyncExternalStore } from 'react';
import type { YearGroup } from '../../api/flashbacks';
import type { Memory } from '../../api/memories';
import { standInOf, startGroup } from './day';
import { storySequence } from './navigation';
import { kindOf, stillOf } from '../../shared/memory-kinds';
import { createFirstFinger } from '../../shared/first-finger';
import { listenToInput } from '../../shared/viewer';
import { createPreload, createPreviews, keepSynced, nextVideo, wantedOf } from './prefetch';
import { type ShownMemory, shownNow, useShown } from './shown-memory';
import { type Across, createStory, type Place, type Turn } from './story';
import { createFramesEntry } from './frames-entry';
import { frozenTopOf, leavingView, storyView } from './story-view';
import { animationsOf } from '../../shared/animations';
import type { User } from '../../api/session';
import { createVideoPlayer } from '../../shared/video';
import { sizeOf } from '../../shared/pop';
import type { Picture } from './transitions';

export function useStory(
  date: string,
  years: readonly YearGroup[],
  year: number,
  close: () => void,
  markSeen: () => void,
  grows: boolean,
) {
  const router = useRouter();
  const { api, queryClient } = router.options.context;
  const { media } = api;
  const { downloads } = media;
  const [{ snapshot, story, frames, sequence, player, subscribe, memoryAt, shownAt, preload }] =
    useState(() => {
      const memoryAt = ({ group, memory }: Place) =>
        (years[group] as YearGroup).memories[memory] as Memory;
      const shownAt = (place: Place) => shownNow(api, queryClient, memoryAt(place));
      const previews = createPreviews(downloads, shownAt);
      const claim = downloads.claim('viewer');
      const story = createStory(
        years.map((group) =>
          group.memories.map((memory) => ({
            kind: kindOf(memory),
            durationSeconds: memory.durationSeconds,
          })),
        ),
        startGroup(years, year),
        close,
        previews.downloaded,
        markSeen,
        () => animationsOf(api.session.user() as User).yearChange,
        grows,
      );
      const frames = createFramesEntry(
        router,
        date,
        year,
        {
          turning: () => story.state().turn !== null,
          openDetails: story.openDetails,
          closeDetails: story.closeDetails,
        },
        () => shownAt(story.state()).cover.burst?.burstId,
      );
      const sequence = storySequence(story);
      const player = createVideoPlayer(
        story,
        (state) => shownAt(state).cover,
        media.renewOnce,
        downloads,
      );
      const sync = () => {
        const state = story.state();
        claim.keep(wantedOf(state, shownAt));
        previews.sync(state, story.mediaFailed);
      };
      const finger = createFirstFinger();
      const subscribe = (listener: () => void) => {
        const stopInput = listenToInput(sequence, finger);
        const stopStory = story.subscribe(() => {
          sync();
          player.sync();
          listener();
        });
        const stopDownloads = downloads.subscribe(() => {
          player.sync();
          story.mediaProgressed();
          sync();
        });
        const stopCache = keepSynced(queryClient.getQueryCache(), sync);
        const stopFrames = router.subscribe('onResolved', () => {
          frames.sync();
        });
        return () => {
          stopFrames();
          stopCache();
          stopStory();
          stopDownloads();
          stopInput();
          claim.withdraw();
        };
      };
      return {
        snapshot: years,
        story,
        frames,
        sequence,
        player,
        subscribe,
        memoryAt,
        shownAt,
        preload: createPreload(),
      };
    });
  const state = useSyncExternalStore(subscribe, story.state);
  const arrived = useSyncExternalStore(downloads.subscribe, downloads.snapshot);
  const { turn } = state;
  const memoryIn = (place: Place | null | undefined) => (place ? memoryAt(place) : null);
  const [shown, previous, next, left] = useShown([
    memoryAt(state),
    memoryIn(state.before),
    memoryIn(state.upcoming[0]),
    memoryIn(turn?.from),
  ]);
  const yearOf = ({ group }: Place) => (snapshot[group] as YearGroup).year;
  const stillOfShown = ({ key, cover }: ShownMemory) => ({
    ...stillOf(cover, arrived.sourceOf(cover.proxies.preview)),
    key,
  });
  const topAcross = (across: Across | null, neighbour: ShownMemory | null) =>
    across &&
    frozenTopOf(yearOf(across.place), neighbour as ShownMemory, across.segments, state.staysPaused);
  const leavingFrom = (turned: Turn, from: ShownMemory) =>
    leavingView(turned, yearOf(turned.from), from, stillOfShown(from));
  return {
    state,
    ...storyView(state, yearOf(state), shown),
    standIn: standInOf(api, queryClient, shown.cover, state),
    nextVideo: preload(nextVideo(state, memoryAt), arrived.picturesSettled),
    source: arrived.sourceOf,
    hiding: (on: boolean) => story.hiding(on),
    hide: (place?: Place) => story.hide(place),
    undo: (place: Place) => {
      story.undo(place);
    },
    mediaReady: () => {
      story.mediaReady(state.visit);
    },
    mediaFailed: () => {
      story.mediaFailed(state.visit);
    },
    sequence,
    neighbours: {
      previous: previous && stillOfShown(previous),
      next: next && stillOfShown(next),
    },
    neighbourTops: {
      previous: topAcross(state.across.previous, previous),
      next: topAcross(state.across.next, next),
    },
    videoEvents: player.events,
    openFrames: () => {
      frames.open();
    },
    closeFrames: (after?: () => void) => {
      frames.close(after);
    },
    togglePause: story.togglePause,
    toggleSound: story.toggleSound,
    replay: story.replay,
    pauseUntilMoved: story.pauseUntilMoved,
    landed: story.landed,
    slid: story.slid,
    leaving: turn && leavingFrom(turn, left as ShownMemory),
    picture: (): Picture => {
      const { cover } = shownAt(story.state());
      return { url: cover.proxies.preview, size: sizeOf(cover.width, cover.height) };
    },
  };
}
