import { expect, it, vi } from 'vitest';
import { createGestures, releaseOf, type Sequence } from './viewer';

function sequence(close = vi.fn()): Sequence {
  const press = () => undefined;
  return {
    previous: press,
    next: press,
    middle: press,
    hold: press,
    release: press,
    toggleSound: press,
    close,
    drag: press,
    dragEnd: press,
    has: () => true,
    keysBlocked: () => false,
  };
}

it.each([
  [800, 1],
  [799.9, 0],
])('closes on a flick down at %f px/s or faster', (speed, closes) => {
  const close = vi.fn();
  const gestures = createGestures(sequence(close));

  gestures.drag({ x: 0, y: 60 });
  gestures.dragEnd({ x: 0, y: 60 }, { x: 0, y: speed }, 768);

  expect(close).toHaveBeenCalledTimes(closes);
});

it.each([
  ['x', { x: -60, y: 300 }, 'next'],
  ['x', { x: 60, y: 300 }, 'previous'],
  ['x', { x: -59, y: 300 }, null],
  ['y', { x: -300, y: 256 }, 'close'],
  ['y', { x: -300, y: 255 }, null],
] as const)('decides a release by the %s axis it locked on, at %o', (axis, offset, move) => {
  expect(releaseOf(axis, offset, { x: 0, y: 0 }, 768, () => true)).toBe(move);
});

it('springs back from a swipe past the last or first memory', () => {
  const has = (step: string) => step === 'previous';

  expect(releaseOf('x', { x: -300, y: 0 }, { x: 0, y: 0 }, 768, has)).toBeNull();
  expect(releaseOf('x', { x: 300, y: 0 }, { x: 0, y: 0 }, 768, has)).toBe('previous');
});

it.each([
  [{ x: 10, y: 0 }, null],
  [{ x: 0, y: -10 }, null],
  [{ x: 11, y: 10 }, 'x'],
  [{ x: -10, y: 11 }, 'y'],
  [{ x: 11, y: -11 }, 'y'],
] as const)('locks a drag at %o on %s', (offset, axis) => {
  expect(createGestures(sequence()).drag(offset)).toBe(axis);
});

it('keeps the axis it locked on for the rest of the drag', () => {
  const gestures = createGestures(sequence());

  gestures.drag({ x: 20, y: 0 });

  expect(gestures.drag({ x: 0, y: 200 })).toBe('x');
});
