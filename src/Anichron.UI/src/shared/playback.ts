import { type Kind, type Load, memoryKind } from './memory-kinds';
import type { MemoryMedia } from '../api/memories';
import type { Circle } from './viewer';

const resumedMilliseconds = 250;

type PlayedBy = 'hold' | 'button';

export type LivePlay =
  { state: 'still'; by?: undefined } | { state: 'loading' | 'playing'; by: PlayedBy };

export interface Playback extends Pick<
  Playing,
  'kind' | 'load' | 'visit' | 'playId' | 'play' | 'muted'
> {
  playsMedia: boolean;
}

export type PlaybackEvents<State extends Playback> = ReturnType<
  typeof createPlayback<unknown>
>['events'] & {
  state: () => State;
  mediaEnded: (visit: number) => void;
};

export function still(): LivePlay {
  return { state: 'still' };
}

export function videoShown({ kind, load, play }: Playback, memory: MemoryMedia) {
  const video = memoryKind(kind).video;
  if (video?.live) return play.state === 'playing';
  return video?.source(memory, load) != null;
}

interface CircleInput extends Pick<
  Playing,
  'load' | 'buffering' | 'canPlay' | 'paused' | 'resumed'
> {
  pauses: boolean;
  ended: boolean;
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

export type LiveState = LivePlay['state'];

interface PlaybackPosition {
  kind: Kind;
  load: Load;
  visit: number;
  playId: number;
  play: LivePlay;
  canPlay: boolean;
  buffering: boolean;
}

export interface Playing extends PlaybackPosition {
  paused: boolean;
  staysPaused: boolean;
  muted: boolean;
  resumed: boolean;
}

interface Stops {
  paused: boolean;
  held: boolean;
  ended: boolean;
  play: LivePlay;
}

export function playsMediaOf({ paused, held, ended, play }: Stops) {
  if (play.by === 'hold') return true;
  return !paused && (play.by === 'button' || !(held || ended));
}

export function liveOf({ play, playsMedia }: Pick<Playback, 'play' | 'playsMedia'>): LiveState {
  return playsMedia ? play.state : 'still';
}

interface PlaybackHost<At> {
  start: At;
  update: (change: () => void) => void;
  kindAt: (place: At) => Kind;
  decoded: (place: At) => boolean;
  settled?: () => void;
}

export function createPlayback<At>({ start, update, kindAt, decoded, settled }: PlaybackHost<At>) {
  let visits = 0;
  const at = (place: At): PlaybackPosition => {
    const kind = kindAt(place);
    const visit = ++visits;
    return {
      kind,
      load: memoryKind(kind).firstLoad(decoded(place)),
      visit,
      playId: visit,
      play: still(),
      canPlay: false,
      buffering: false,
    };
  };
  let position = at(start);
  let paused = false;
  let untilMoved = false;
  let muted = true;
  let resumed = false;
  const staysPaused = () => paused && !untilMoved;
  const resumedClock = createClock(() => {
    update(() => {
      resumed = false;
    });
  });

  function settle(visit: number, load: Load, from: readonly Load[] = ['loading']) {
    if (visit === position.visit && from.includes(position.load))
      update(() => {
        position = { ...position, load, buffering: false };
        settled?.();
      });
  }

  function buffer(visit: number, buffering: boolean) {
    if (visit === position.visit && position.load === 'shown')
      update(() => {
        position = { ...position, buffering };
      });
  }

  return {
    playing: (): Playing => ({ ...position, paused, staysPaused: staysPaused(), muted, resumed }),
    resumedClock,
    settle,
    enter(place: At) {
      position = at(place);
      resumed = false;
      paused = staysPaused();
    },
    unpause() {
      paused = false;
    },
    pauseUntilMoved() {
      if (paused) return;
      paused = true;
      untilMoved = true;
    },
    play(by: PlayedBy) {
      const { kind, load, play } = position;
      if (memoryKind(kind).liveButton && load === 'shown' && play.state !== 'playing')
        position = { ...position, play: { state: 'loading', by }, playId: ++visits };
    },
    stopPlay(by?: PlayedBy) {
      if (by === undefined || position.play.by === by) position = { ...position, play: still() };
    },
    events: {
      togglePause: () => {
        update(() => {
          paused = !paused;
          untilMoved = false;
          resumed = !paused;
          resumedClock.set(resumedMilliseconds);
        });
      },
      toggleSound: () => {
        if (memoryKind(position.kind).sound)
          update(() => {
            muted = !muted;
          });
      },
      mediaReady: (visit: number) => {
        settle(visit, 'shown');
      },
      mediaCanPlay: () => {
        update(() => {
          position = { ...position, canPlay: true };
        });
      },
      mediaPlaying: (visit: number) => {
        settle(visit, 'shown');
        buffer(visit, false);
      },
      mediaWaiting: (visit: number) => {
        buffer(visit, true);
      },
      mediaFailed: (visit: number) => {
        settle(visit, 'failed', ['loading', 'shown']);
      },
      livePlaying: () => {
        const { play } = position;
        if (play.state !== 'still')
          update(() => {
            position = { ...position, play: { ...play, state: 'playing' } };
          });
      },
      liveEnded: () => {
        update(() => {
          position = { ...position, play: still() };
        });
      },
    },
  };
}
