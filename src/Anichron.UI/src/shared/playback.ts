import { type Kind, type Load, memoryKind } from './memory-kinds';
import type { MemoryMedia } from '../api/memories';
import type { Circle } from './viewer';

type PlayedBy = 'hold' | 'button';

export type LivePlay =
  { state: 'still'; by?: undefined } | { state: 'loading' | 'playing'; by: PlayedBy };

export interface Playback {
  kind: Kind;
  load: Load;
  visit: number;
  playId: number;
  play: LivePlay;
  muted: boolean;
  playsMedia: boolean;
}

export interface PlaybackEvents<State extends Playback> {
  state: () => State;
  mediaCanPlay: () => void;
  mediaPlaying: (visit: number) => void;
  mediaWaiting: (visit: number) => void;
  mediaEnded: (visit: number) => void;
  mediaFailed: (visit: number) => void;
  livePlaying: () => void;
  liveEnded: () => void;
}

export function still(): LivePlay {
  return { state: 'still' };
}

export function videoShown({ kind, load, play }: Playback, memory: MemoryMedia) {
  const video = memoryKind(kind).video;
  if (video?.live) return play.state === 'playing';
  return video?.source(memory, load) != null;
}

interface CircleInput {
  pauses: boolean;
  load: Load;
  ended: boolean;
  buffering: boolean;
  canPlay: boolean;
  paused: boolean;
  resumed: boolean;
}

export function circleOf(state: CircleInput): Circle | null {
  const { pauses, load, ended, buffering, canPlay, paused, resumed } = state;
  if (!pauses || load === 'failed' || ended) return null;
  if (buffering || (load === 'loading' && !(canPlay && paused))) return 'loading';
  if (paused) return 'paused';
  return resumed ? 'resumed' : null;
}

export function createClock(end: () => void) {
  let remaining = 0;
  let startedAt = 0;
  let timer: ReturnType<typeof setTimeout> | undefined;
  return {
    set(milliseconds: number) {
      remaining = milliseconds;
    },
    stop() {
      if (timer === undefined) return;
      clearTimeout(timer);
      timer = undefined;
      remaining -= Date.now() - startedAt;
    },
    start() {
      if (timer !== undefined) return;
      startedAt = Date.now();
      timer = setTimeout(end, remaining);
    },
  };
}
