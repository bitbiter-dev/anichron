import { expect, it, vi } from 'vitest';
import { advance, runAllTimers } from '../test/time';
import { createCountdown } from './countdown';

function watchCountdown(seconds: number) {
  const countdown = createCountdown(seconds);
  const seen: number[] = [];
  const stop = countdown.subscribe(() => {
    seen.push(countdown.remaining());
  });
  return { countdown, seen, stop };
}

it('counts down once a second and leaves no timer at 0', async () => {
  const { seen } = watchCountdown(3);

  await runAllTimers();

  expect(seen).toEqual([2, 1, 0]);
  expect(vi.getTimerCount()).toBe(0);
});

it('leaves no timer once its last subscriber leaves, and tells it nothing more', () => {
  const { countdown, seen, stop } = watchCountdown(3);

  stop();
  countdown.start(5);

  expect(seen).toEqual([]);
  expect(vi.getTimerCount()).toBe(0);
});

it('keeps counting while another subscriber stays', async () => {
  const { countdown, seen } = watchCountdown(3);
  const stop = countdown.subscribe(() => undefined);

  stop();
  await runAllTimers();

  expect(seen).toEqual([2, 1, 0]);
});

it('arms nothing while no one subscribes', () => {
  createCountdown(3);

  expect(vi.getTimerCount()).toBe(0);
});

it('keeps one timer when it starts again', () => {
  const { countdown, seen } = watchCountdown(3);

  countdown.start(5);

  expect(seen).toEqual([5]);
  expect(vi.getTimerCount()).toBe(1);
});

it('catches up when a subscriber returns, then ticks on the whole second', async () => {
  const countdown = createCountdown(3);
  countdown.subscribe(() => undefined)();
  await advance(1500);
  const seen: number[] = [];
  countdown.subscribe(() => {
    seen.push(countdown.remaining());
  });

  await advance(0);
  expect(seen).toEqual([2]);
  await advance(499);
  expect(seen).toEqual([2]);
  await advance(1);
  expect(seen).toEqual([2, 1]);
});

it('stops at 0 when a subscriber returns after the deadline', async () => {
  const countdown = createCountdown(3);
  countdown.subscribe(() => undefined)();
  await advance(10_000);
  countdown.subscribe(() => undefined);

  await runAllTimers();

  expect(countdown.remaining()).toBe(0);
  expect(vi.getTimerCount()).toBe(0);
});
