import { useRouter } from '@tanstack/react-router';
import { useState, useSyncExternalStore } from 'react';
import type { YearGroup } from '../../api/flashbacks';
import type { Memory } from '../../api/memories';
import { coverOf, framesShown } from './burst';
import { framesOf, previewOf, standInOf, startGroup } from './day';
import { storySequence } from './navigation';
import { kindOf, stillOf } from '../../shared/memory-kinds';
import { listenToInput } from '../../shared/viewer';
import { createPreload, createPreviews, keepSynced, nextVideo, wantedOf } from './prefetch';
import { type Across, createStory, type Place } from './story';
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
  const { api, queryClient, transitions } = router.options.context;
  const { media } = api;
  const { downloads } = media;
  const [{ snapshot, story, frames, sequence, player, subscribe, memoryAt, previewAt, preload }] =
    useState(() => {
      const memoryAt = ({ group, memory }: Place) =>
        (years[group] as YearGroup).memories[memory] as Memory;
      const previewAt = (place: Place) => previewOf(api, queryClient, memoryAt(place));
      const framesAt = (place: Place) =>
        framesShown(framesOf(api, queryClient, memoryAt(place))) ?? [];
      const previews = createPreviews(downloads, previewAt);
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
        () => memoryAt(story.state()).burst?.burstId,
      );
      const sequence = storySequence(story, transitions.hold);
      const player = createVideoPlayer(story, memoryAt, media.renewOnce, downloads);
      const sync = () => {
        const state = story.state();
        claim.keep(wantedOf(state, previewAt, memoryAt, framesAt));
        previews.sync(state, story.mediaFailed);
      };
      const subscribe = (listener: () => void) => {
        const stopInput = listenToInput(sequence);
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
        previewAt,
        preload: createPreload(),
      };
    });
  const state = useSyncExternalStore(subscribe, story.state);
  const arrived = useSyncExternalStore(downloads.subscribe, downloads.snapshot);
  const group = snapshot[state.group] as YearGroup;
  const stillOfPlace = (place: Place) =>
    stillOf(memoryAt(place), arrived.sourceOf(previewAt(place)));
  const stillAt = (place: Place | null | undefined) => (place ? stillOfPlace(place) : null);
  const { turn } = state;
  const topAcross = (across: Across | null) =>
    across && frozenTopOf(snapshot[across.place.group] as YearGroup, across.place, across.segments);
  return {
    state,
    group,
    ...storyView(state, group),
    standIn: standInOf(api, queryClient, memoryAt(state), state.load),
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
    neighbours: { previous: stillAt(state.before), next: stillAt(state.upcoming[0]) },
    neighbourTops: {
      previous: topAcross(state.across.previous),
      next: topAcross(state.across.next),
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
    landed: story.landed,
    slid: story.slid,
    leaving:
      turn && leavingView(turn, snapshot[turn.from.group] as YearGroup, stillOfPlace(turn.from)),
    picture: (): Picture => {
      const memory = memoryAt(story.state());
      const cover = coverOf(memory, framesOf(api, queryClient, memory));
      return { url: cover.proxies.preview, size: sizeOf(cover.width, cover.height) };
    },
  };
}
