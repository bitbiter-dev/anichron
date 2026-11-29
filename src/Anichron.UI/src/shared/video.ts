import type { MemoryMedia } from '../api/memories';
import type { Downloads, Renewal } from '../api/media';
import { shownSource } from './media';
import { memoryKind } from './memory-kinds';
import type { Playback, PlaybackEvents } from './playback';

type InMemory = Pick<Downloads, 'sourceOf' | 'failed'>;

interface Source {
  src: string;
  poster: string;
  live: boolean;
}

interface MediaEvents {
  canPlay: () => void;
  playing: () => void;
  waiting: () => void;
  ended: () => void;
  error: () => void;
}

function sourceOf(
  { kind, load, play }: Playback,
  memory: MemoryMedia,
  downloads: InMemory,
): Source | null {
  const video = memoryKind(kind).video;
  const url = video?.source(memory, load);
  if (!video || !url) return null;
  const poster = downloads.sourceOf(memory.proxies.preview) ?? '';
  if (!video.live) return { src: url, poster, live: false };
  const src = shownSource(downloads, url);
  return play.state !== 'still' && src ? { src, poster, live: true } : null;
}

export function createVideoPlayer<State extends Playback>(
  playback: PlaybackEvents<State>,
  memoryOf: (state: State) => MemoryMedia,
  renewOnce: () => Renewal,
  downloads: InMemory,
) {
  let element: HTMLVideoElement | null = null;
  let visit = 0;
  let playId = 0;
  let events: MediaEvents;
  let source: Source;
  let renewal: Renewal;
  let playing: boolean;

  function load(video: HTMLVideoElement) {
    video.src = source.src;
    playing = false;
  }

  function playOrPause(video: HTMLVideoElement) {
    const wanted = playback.state().playsMedia;
    if (wanted === playing) return;
    playing = wanted;
    if (wanted)
      video.play().catch(() => {
        playing = false;
      });
    else video.pause();
  }

  function sync() {
    if (!element) return;
    const state = playback.state();
    const wanted = sourceOf(state, memoryOf(state), downloads);
    element.muted = state.muted || wanted?.live === true;
    if (!wanted) {
      element.pause();
      if (element.hasAttribute('src')) {
        element.removeAttribute('src');
        element.load();
      }
      return;
    }
    if (state.playId !== playId) {
      playId = state.playId;
      visit = state.visit;
      events = wanted.live ? liveEvents : videoEvents;
      source = wanted;
      renewal = renewOnce();
      load(element);
    }
    element.poster = wanted.poster;
    playOrPause(element);
  }

  function failed() {
    const failing = visit;
    void renewal(source.src).then((renewed) => {
      if (!renewed) playback.mediaFailed(failing);
      else if (element && playback.state().visit === failing) {
        load(element);
        playOrPause(element);
      }
    });
  }

  const liveEvents: MediaEvents = {
    canPlay: () => undefined,
    playing: playback.livePlaying,
    waiting: () => undefined,
    ended: playback.liveEnded,
    error: playback.liveEnded,
  };
  const videoEvents: MediaEvents = {
    canPlay: playback.mediaCanPlay,
    playing: () => {
      playback.mediaPlaying(visit);
    },
    waiting: () => {
      playback.mediaWaiting(visit);
    },
    ended: () => {
      playback.mediaEnded(visit);
    },
    error: failed,
  };

  return {
    sync,
    events: {
      ref: (video: HTMLVideoElement | null) => {
        element = video;
        sync();
      },
      onCanPlay: () => {
        events.canPlay();
      },
      onPlaying: () => {
        events.playing();
      },
      onWaiting: () => {
        events.waiting();
      },
      onEnded: () => {
        events.ended();
      },
      onError: () => {
        events.error();
      },
    },
  };
}
