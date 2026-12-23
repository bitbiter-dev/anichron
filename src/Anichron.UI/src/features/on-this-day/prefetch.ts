import type { QueryCache } from '@tanstack/react-query';
import type { Memory } from '../../api/memories';
import type { Downloads, Wanted } from '../../api/media';
import { kindOf } from '../../shared/memory-kinds';
import type { ShownMemory } from './shown-memory';
import { kindInStory, type Place, type StoryState } from './story';

type MemoryAt = (place: Place) => Memory;
type ShownAt = (place: Place) => ShownMemory;

function previewOf({ cover }: ShownMemory) {
  return cover.proxies.preview;
}

export function wantedOf(state: StoryState, shownAt: ShownAt): Wanted {
  const picturesOf = (urls: readonly (string | null)[]) =>
    urls.flatMap((url) => (url ? [{ url, kind: 'picture' as const }] : []));
  const pictures = (places: readonly Place[]) => picturesOf(places.map(shownAt).map(previewOf));
  const frames = state.details ? shownAt(state).frames.map(({ proxies }) => proxies.preview) : [];
  const videoOf = (place: Place) => {
    const { cover } = shownAt(place);
    return kindInStory(kindOf(cover)).downloadsVideo ? cover.livePhotoVideoUrl : null;
  };
  const videos = (urls: readonly (string | null)[]) =>
    urls.flatMap((url) => (url ? [{ url, kind: 'video' as const }] : []));
  const current = videoOf(state);
  return [
    ...pictures([state]),
    ...picturesOf(frames),
    ...videos(state.play.state === 'still' ? [] : [current]),
    ...pictures(state.upcoming),
    ...videos([current, state.upcoming.map(videoOf).find(Boolean) ?? null]),
    ...pictures(state.before ? [state.before] : []),
    ...pictures(state.turn ? [state.turn.from] : []),
  ];
}

export function createPreviews(
  downloads: Pick<Downloads, 'sourceOf' | 'failed' | 'retry'>,
  shownAt: ShownAt,
) {
  let visit = 0;
  return {
    downloaded: (place: Place) => downloads.sourceOf(previewOf(shownAt(place))) !== null,
    sync(state: StoryState, failed: (visit: number) => void) {
      const url = previewOf(shownAt(state));
      if (state.visit !== visit) downloads.retry(url);
      visit = state.visit;
      if (kindInStory(state.kind).loadsPreview && downloads.failed(url)) failed(state.visit);
    },
  };
}

export function nextVideo({ upcoming }: StoryState, memoryAt: MemoryAt) {
  const video = upcoming.map(memoryAt).find((memory) => kindInStory(kindOf(memory)).warmsVideo);
  return video?.proxies.video ?? null;
}

export function createPreload() {
  let preloading: string | null = null;
  return (next: string | null, picturesSettled: boolean) => {
    if (picturesSettled) preloading = next;
    return next === preloading ? next : null;
  };
}

export function keepSynced(cache: Pick<QueryCache, 'subscribe'>, sync: () => void) {
  const stop = cache.subscribe(sync);
  sync();
  return stop;
}
