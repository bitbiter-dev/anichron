import { createTapGuard, downSwipeOf, type Point, sideSwipeOf, type Swipe } from './frames';
import { listen } from './listen';

const lockPixels = 10;
const resistance = 0.2;

export type Step = 'previous' | 'next';

export type Tap = Step | 'middle';

export type Circle = 'loading' | 'paused' | 'resumed';

type Press = () => void;

export type Keys = Partial<Record<string, readonly [Press, Press | undefined]>>;

export type SequencePress = Tap | 'hold' | 'release' | 'toggleSound' | 'close' | 'drag' | 'dragEnd';

export type Sequence = Record<SequencePress, Press> & {
  has: (step: Step) => boolean;
  crosses?: (step: Step) => boolean;
  keysBlocked: () => boolean;
  keys?: Keys;
};

type Axis = 'x' | 'y';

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

export function listenToInput(sequence: Sequence) {
  const onKey = (event: Event) => {
    const press = keyOf(sequence, event as KeyboardEvent);
    if (press && !sequence.keysBlocked()) press();
  };
  const stops = [
    listen(document, 'keydown', onKey),
    ...['pointerup', 'pointercancel'].map((type) => listen(window, type, sequence.release)),
  ];
  return () => {
    for (const stop of stops) stop();
  };
}

function lockOf({ x, y }: Point): Axis | null {
  if (Math.max(Math.abs(x), Math.abs(y)) <= lockPixels) return null;
  return Math.abs(x) > Math.abs(y) ? 'x' : 'y';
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

export function chromeOf(growing = false) {
  return growing ? { opacity: 0, pointerEvents: 'none' as const } : undefined;
}

export function createGestures(sequence: Sequence) {
  const guard = createTapGuard();
  let axis: Axis | null = null;
  const crosses = (step: Step) => sequence.crosses?.(step) ?? false;
  const crossingOffset = (x: number) =>
    (crosses('next') ? Math.min(x, 0) : 0) + (crosses('previous') ? Math.max(x, 0) : 0);
  return {
    hold: sequence.hold,
    pressStart: guard.pressStart,
    dragStart: guard.dragStart,
    tap: (move: Tap) => () => {
      if (guard.tapped()) sequence[move]();
    },
    drag: (offset: Point) => {
      if (axis) return axis;
      axis = lockOf(offset);
      if (axis === 'x') sequence.drag();
      return axis;
    },
    crossingOffset,
    barOpacity: (x: number, width: number) =>
      Math.max(1 - (2 * Math.abs(crossingOffset(x))) / width, 0),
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
      if (ended === 'x') sequence.dragEnd();
      return move;
    },
  };
}

export type Gestures = ReturnType<typeof createGestures>;
