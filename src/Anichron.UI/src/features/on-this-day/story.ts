import { type Kind, type Load, memoryKind } from '../../shared/memory-kinds';
import {
  createClock,
  createPlayback,
  type PlaybackEvents,
  type Playing,
  playsMediaOf,
} from '../../shared/playback';
import type { Direction } from '../../shared/ui/shove';
import type { PausingPress, SequencePress, Step } from '../../shared/viewer';

const memoryMilliseconds = 5000;
const loadMilliseconds = 10_000;
const videoMilliseconds = 120_000;
const upcomingCount = 2;

export interface StoryMemory {
  kind: Kind;
  durationSeconds: number | null;
}

interface KindInStory {
  length: (load: Load, durationSeconds: number | null) => number;
  timeLimit: (load: Load) => number;
  loadsPreview: boolean;
  warmsVideo: boolean;
  downloadsVideo: boolean;
}

export function kindInStory(kind: Kind): KindInStory {
  const picture: KindInStory = {
    length: () => memoryMilliseconds,
    timeLimit: () => memoryMilliseconds,
    loadsPreview: true,
    warmsVideo: false,
    downloadsVideo: false,
  };

  const kinds: Record<Kind, KindInStory> = {
    unready: picture,
    picture,
    video: {
      ...picture,
      length: (load, durationSeconds) =>
        load === 'failed'
          ? memoryMilliseconds
          : Math.min((durationSeconds ?? Infinity) * 1000, videoMilliseconds),
      timeLimit: (load) => (load === 'failed' ? memoryMilliseconds : videoMilliseconds),
      loadsPreview: false,
      warmsVideo: true,
    },
    live: { ...picture, downloadsVideo: true },
    burst: picture,
  };
  return kinds[kind];
}

export interface Place {
  group: number;
  memory: number;
}

export interface Turn {
  from: Place;
  direction: Direction;
  shown: readonly number[];
  paused: boolean;
}

export interface Across {
  place: Place;
  segments: SegmentState[];
}

export interface StoryState extends Place, Playing {
  shown: readonly number[];
  held: boolean;
  details: boolean;
  ended: boolean;
  growing: boolean;
  turn: Turn | null;
  running: boolean;
  playsMedia: boolean;
  length: number;
  before: Place | null;
  upcoming: readonly Place[];
  across: Record<Step, Across | null>;
}

export type Story = Record<
  | SequencePress
  | PausingPress
  | 'nextGroup'
  | 'previousGroup'
  | 'openDetails'
  | 'closeDetails'
  | 'replay'
  | 'landed'
  | 'pauseUntilMoved'
  | 'slid',
  () => void
> &
  PlaybackEvents<StoryState> & {
    subscribe: (listener: () => void) => () => void;
    mediaProgressed: () => void;
    hiding: (on: boolean) => Place;
    hide: (place?: Place) => Place;
    undo: (place: Place) => void;
  };

export type SegmentState = 'seen' | 'playing' | 'next';

export function segmentState(index: number, current: number, ended: boolean): SegmentState {
  if (index < current || ended) return 'seen';
  return index === current ? 'playing' : 'next';
}

function segmentsUpTo(shown: readonly number[], end: number): SegmentState[] {
  return shown.map((memory) => (memory < end ? 'seen' : 'next'));
}

export function leftSegments({ from, direction, shown }: Turn): SegmentState[] {
  return segmentsUpTo(shown, direction === 'forward' ? from.memory + 1 : from.memory);
}

function timeLimitOf({ kind, load }: Pick<Playing, 'kind' | 'load'>) {
  return load === 'loading' ? loadMilliseconds : kindInStory(kind).timeLimit(load);
}

export function createStory(
  kinds: readonly (readonly StoryMemory[])[],
  group: number,
  close: () => void,
  decoded: (place: Place) => boolean,
  markSeen: () => void,
  slides: () => boolean,
  grows = false,
): Story {
  const memories = (group: number) => kinds[group] as readonly StoryMemory[];
  const hidden = new Set<string>();
  const keyOf = ({ group, memory }: Place) => `${String(group)}/${String(memory)}`;
  const shown = (group: number) =>
    [...memories(group).keys()].filter((memory) => !hidden.has(keyOf({ group, memory })));
  const groupsShown = () => [...kinds.keys()].filter((group) => shown(group).length > 0);
  const first = (group: number): Place => ({ group, memory: shown(group)[0] as number });
  const places = () =>
    groupsShown().flatMap((group) => shown(group).map((memory) => ({ group, memory })));
  const isAfter = (place: Place, { group, memory }: Place) =>
    place.group > group || (place.group === group && place.memory > memory);
  const upcoming = (from: Place) =>
    places()
      .filter((place) => isAfter(place, from))
      .slice(0, upcomingCount);
  const before = (from: Place) => places().findLast((place) => isAfter(from, place)) ?? null;
  const acrossOf = (to: Place | null | undefined): Across | null => {
    if (!to || to.group === place.group) return null;
    return { place: to, segments: segmentsUpTo(shown(to.group), to.memory) };
  };
  let place: Place = { group, memory: 0 };
  let held = false;
  let dragging = false;
  let details = false;
  let ended = false;
  let growing = grows;
  let hiding = false;
  let turn: Turn | null = null;
  const clock = createClock(expire);
  const playback = createPlayback({
    start: place,
    update,
    kindAt: ({ group, memory }) => (memories(group)[memory] as StoryMemory).kind,
    decoded,
    settled: () => {
      clock.set(timeLimitOf(playback.playing()));
    },
  });
  let state = stateOf();
  clock.set(timeLimitOf(playback.playing()));
  let notify: (() => void) | undefined;
  let marked = false;

  function markIfLast() {
    const last = places().at(-1) as Place;
    if (marked || last.group !== place.group || last.memory !== place.memory) return;
    marked = true;
    markSeen();
  }

  function stopped() {
    const { paused, play, buffering } = playback.playing();
    return (
      growing ||
      hiding ||
      turn !== null ||
      paused ||
      held ||
      dragging ||
      details ||
      ended ||
      play.state === 'playing' ||
      buffering
    );
  }

  function stateOf(): StoryState {
    const playing = playback.playing();
    const { kind, load } = playing;
    const { durationSeconds } = memories(place.group)[place.memory] as StoryMemory;
    return {
      ...place,
      ...playing,
      shown: shown(place.group),
      held,
      details,
      ended,
      growing,
      turn,
      running: load !== 'loading' && !stopped(),
      playsMedia: !turn && !hiding && playsMediaOf({ ...playing, stopped: held || ended }),
      length: kindInStory(kind).length(load, durationSeconds),
      before: before(place),
      upcoming: upcoming(place),
      across: { previous: acrossOf(before(place)), next: acrossOf(upcoming(place)[0]) },
    };
  }

  function stop() {
    clock.stop();
    playback.resumedClock.stop();
  }

  function start() {
    if (!notify || stopped()) return;
    clock.start();
    const { resumed, load } = playback.playing();
    if (resumed && load !== 'loading') playback.resumedClock.start();
  }

  function expire() {
    const { load, visit } = playback.playing();
    if (load === 'loading') playback.settle(visit, 'failed');
    else next(rest);
  }

  function update(change: () => void) {
    stop();
    change();
    state = stateOf();
    if (notify) markIfLast();
    notify?.();
    start();
  }

  function turnTo(group: number) {
    if (group === place.group || dragging || !slides()) return;
    const directions = { [-1]: 'back', 1: 'forward' } as const;
    const direction = directions[Math.sign(group - place.group) as -1 | 1];
    const { paused } = playback.playing();
    turn = { from: place, direction, shown: shown(place.group), paused };
  }

  function show({ group, memory }: Place) {
    update(() => {
      turnTo(group);
      place = { group, memory };
      playback.enter(place);
      ended = false;
      clock.set(timeLimitOf(playback.playing()));
    });
  }

  function setDetails(open: boolean) {
    update(() => {
      details = open;
    });
  }

  function rest() {
    update(() => {
      ended = true;
      playback.stopPlay();
    });
  }

  function nextGroup(atEnd = close) {
    const later = groupsShown().find((group) => group > place.group);
    if (later === undefined) atEnd();
    else show(first(later));
  }

  function next(atEnd = close) {
    const { group, memory } = place;
    const later = shown(group).find((index) => index > memory);
    if (later === undefined) nextGroup(atEnd);
    else show({ group, memory: later });
  }

  function previous() {
    const { group, memory } = place;
    const earlier = shown(group).findLast((index) => index < memory);
    const before = groupsShown().findLast((index) => index < group);
    if (earlier !== undefined) show({ group, memory: earlier });
    else if (before === undefined) show(place);
    else show({ group: before, memory: shown(before).at(-1) as number });
  }

  const moves = {
    togglePause: playback.events.togglePause,
    toggleSound: playback.events.toggleSound,
    replay() {
      update(() => {
        playback.unpause();
        playback.play('button');
      });
    },
    hold() {
      if (dragging) return;
      update(() => {
        held = true;
        playback.play('hold');
      });
    },
    drag() {
      update(() => {
        dragging = true;
        held = false;
        playback.stopPlay('hold');
      });
    },
    middle() {
      if (memoryKind(playback.playing().kind).pauses) playback.events.togglePause();
      else next();
    },
    openDetails() {
      setDetails(true);
    },
    next() {
      next();
    },
    previous,
    nextGroup() {
      nextGroup();
    },
    previousGroup() {
      const { group } = place;
      show(first(groupsShown().findLast((index) => index < group) ?? group));
    },
  };

  return {
    state: () => state,
    subscribe(listener) {
      notify = listener;
      markIfLast();
      start();
      return () => {
        notify = undefined;
        stop();
      };
    },
    ...playback.events,
    ...ignoredWhileTurning(moves),
    mediaProgressed() {
      const { load, kind } = playback.playing();
      if (load !== 'loading' || !kindInStory(kind).loadsPreview) return;
      stop();
      clock.set(loadMilliseconds);
      start();
    },
    mediaEnded(visit) {
      if (visit === playback.playing().visit) next(rest);
    },
    release() {
      update(() => {
        held = false;
        playback.stopPlay('hold');
      });
    },
    dragEnd() {
      update(() => {
        dragging = false;
      });
    },
    closeDetails() {
      setDetails(false);
    },
    pauseUntilMoved() {
      update(() => {
        playback.pauseUntilMoved();
      });
    },
    landed() {
      update(() => {
        growing = false;
      });
    },
    slid() {
      update(() => {
        turn = null;
      });
    },
    close,
    hiding(on) {
      update(() => {
        hiding = on;
      });
      return place;
    },
    hide(gone = place) {
      hidden.add(keyOf(gone));
      if (gone.group === place.group && gone.memory === place.memory) next();
      else update(() => undefined);
      return gone;
    },
    undo(back) {
      hidden.delete(keyOf(back));
      show(back);
    },
  };

  function ignoredWhileTurning<Moves extends Record<string, () => void>>(moves: Moves) {
    const guarded = Object.entries(moves).map(([name, move]) => [
      name,
      () => {
        if (!turn) move();
      },
    ]);
    return Object.fromEntries(guarded) as Moves;
  }
}
