import type { MotionValue } from 'motion/react';
import type { FirstFinger } from './first-finger';
import { axisOf, createTapGuard, downSwipeOf, type Point, sideSwipeOf, type Swipe } from './frames';
import { listen } from './listen';

const resistance = 0.2;

export type Step = 'previous' | 'next';

export type Tap = Step | 'middle';

export type Circle = 'loading' | 'paused' | 'resumed';

type Press = () => void;

export type Keys = Partial<Record<string, readonly [Press, Press | undefined]>>;

export type SequencePress = Tap | 'toggleSound' | 'close';

export type PausingPress = 'hold' | 'release' | 'drag' | 'dragEnd';

export type Sequence = Record<SequencePress, Press> & {
  has: (step: Step) => boolean;
  keysBlocked: () => boolean;
  keys?: Keys;
  pausing?: Record<PausingPress, Press>;
};

type Axis = NonNullable<ReturnType<typeof axisOf>>;

function keyOf(sequence: Sequence, event: KeyboardEvent) {
  if (event.repeat || event.altKey || event.ctrlKey || event.metaKey) return undefined;
  const { previous, next, middle, toggleSound } = sequence;
  const keys: Keys = {
    ArrowLeft: [previous, previous],
    ArrowRight: [next, next],
    ' ': [middle, undefined],
    Enter: [middle, undefined],
    m: [toggleSound, undefined],
    M: [toggleSound, toggleSound],
    ...sequence.keys,
  };
  return keys[event.key]?.[Number(event.shiftKey)];
}

export function listenToInput(sequence: Sequence, finger: FirstFinger) {
  const onKey = (event: Event) => {
    const press = keyOf(sequence, event as KeyboardEvent);
    if (press && !sequence.keysBlocked()) press();
  };
  const release = () => sequence.pausing?.release();
  const stops = [
    listen(document, 'keydown', onKey),
    finger.attach(),
    finger.listen('pointerup', release),
    finger.listen('pointercancel', release),
  ];
  return () => {
    for (const stop of stops) stop();
  };
}

export function releaseOf(
  axis: Axis | null,
  offset: Point,
  velocity: Point,
  height: number,
  has: (step: Step) => boolean,
): Step | 'close' | null {
  const moves: Record<Swipe, Step | 'close'> = { left: 'next', right: 'previous', down: 'close' };
  const swipe = axis === 'x' ? sideSwipeOf(offset.x) : downSwipeOf(offset.y, velocity.y, height);
  const move = swipe && moves[swipe];
  return move && (move === 'close' || has(move)) ? move : null;
}

export function createGestures(sequence: Sequence) {
  const guard = createTapGuard();
  let axis: Axis | null = null;
  return {
    hold: () => sequence.pausing?.hold(),
    pressStart: guard.pressStart,
    dragStart: guard.dragStart,
    tap: (move: Tap) => () => {
      if (guard.tapped()) sequence[move]();
    },
    drag: (offset: Point) => {
      if (axis) return axis;
      axis = axisOf(offset.x, offset.y);
      if (axis === 'x') sequence.pausing?.drag();
      return axis;
    },
    trackOffset: (x: number) => {
      const toNext = Math.min(x, 0);
      const toPrev = Math.max(x, 0);
      return (
        toNext * (sequence.has('next') ? 1 : resistance) +
        toPrev * (sequence.has('previous') ? 1 : resistance)
      );
    },
    dragEnd: (offset: Point, velocity: Point, height: number) => {
      const ended = axis;
      axis = null;
      const move = releaseOf(ended, offset, velocity, height, sequence.has);
      if (move) sequence[move]();
      if (ended === 'x') sequence.pausing?.dragEnd();
      return move;
    },
  };
}

export type Gestures = ReturnType<typeof createGestures>;

export interface Dims {
  backdrop: number;
  fill: number;
}

export interface ViewerHandle {
  track: MotionValue<number>;
  card: () => HTMLDivElement | null;
  dims: () => Dims;
}
