import { fireEvent } from '@testing-library/react';
import { expect, it, vi } from 'vitest';
import { createFirstFinger } from './first-finger';
import { createGestures, listenToInput, releaseOf, type Sequence } from './viewer';

function sequence(close = vi.fn(), has: Sequence['has'] = () => true) {
  return {
    previous: vi.fn(),
    next: vi.fn(),
    middle: vi.fn(),
    hold: vi.fn(),
    release: vi.fn(),
    toggleSound: vi.fn(),
    close,
    drag: vi.fn(),
    dragEnd: vi.fn(),
    has,
    keysBlocked: () => false,
  } satisfies Sequence;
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

it.each([
  ['ArrowLeft', false, 'previous'],
  ['ArrowLeft', true, 'previous'],
  ['ArrowRight', false, 'next'],
  ['ArrowRight', true, 'next'],
  [' ', false, 'middle'],
] as const)('takes %j (shift %s) as %s unless the mode has its own key', (key, shiftKey, press) => {
  const browsing = sequence();
  const stop = listenToInput(browsing, createFirstFinger());

  fireEvent.keyDown(document, { key, shiftKey });
  stop();

  expect(browsing[press]).toHaveBeenCalledTimes(1);
});

it('closes on a pull down with no memory on either side', () => {
  const close = vi.fn();
  const gestures = createGestures(sequence(close, () => false));
  gestures.drag({ x: 0, y: 300 });
  gestures.dragEnd({ x: 0, y: 300 }, { x: 0, y: 0 }, 768);
  expect(close).toHaveBeenCalledTimes(1);
});

it('stops a drag of the track alone, never a pull', () => {
  const pulled = sequence();
  const gestures = createGestures(pulled);

  gestures.drag({ x: 0, y: 100 });
  gestures.dragEnd({ x: 0, y: 100 }, { x: 0, y: 0 }, 768);

  expect(pulled.drag).not.toHaveBeenCalled();
  expect(pulled.dragEnd).not.toHaveBeenCalled();
});

it('holds the track back only towards a side with no memory', () => {
  const gestures = createGestures(sequence(vi.fn(), (step) => step === 'previous'));

  expect(gestures.trackOffset(100)).toBe(100);
  expect(gestures.trackOffset(-100)).toBe(-20);
});

it('holds the track back to the right when there is no previous memory', () => {
  const gestures = createGestures(sequence(vi.fn(), () => false));
  expect(gestures.trackOffset(50)).toBe(50 * 0.2);
});

it('does not hold the track back to the left when there is a next memory', () => {
  const gestures = createGestures(sequence(vi.fn(), (step) => step === 'next'));
  expect(gestures.trackOffset(-80)).toBe(-80);
});
