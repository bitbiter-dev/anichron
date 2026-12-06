import { expect, it, vi } from 'vitest';
import { createYearTransitionTracker } from './year-transition';
import { advance } from '../../test/time';

it('fires the listener when the year changes from a known year', () => {
  const tracker = createYearTransitionTracker();
  const listener = vi.fn();
  tracker.subscribe(listener);

  tracker.sync(2025);
  expect(listener).not.toHaveBeenCalled();

  tracker.sync(2024);
  expect(listener).toHaveBeenCalledOnce();
});

it('does not fire the listener on the first sync call', () => {
  const tracker = createYearTransitionTracker();
  const listener = vi.fn();
  tracker.subscribe(listener);

  tracker.sync(2025);

  expect(listener).not.toHaveBeenCalled();
  expect(tracker.snapshot()).toBeNull();
});

it('does not fire the listener when the year stays the same', () => {
  const tracker = createYearTransitionTracker();
  const listener = vi.fn();
  tracker.subscribe(listener);
  tracker.sync(2025);

  tracker.sync(2025);

  expect(listener).toHaveBeenCalledTimes(0);
});

it('clears the overlay after 600 ms', async () => {
  const tracker = createYearTransitionTracker();
  const listener = vi.fn();
  tracker.subscribe(listener);
  tracker.sync(2025);
  tracker.sync(2024);
  expect(tracker.snapshot()).toBe(2024);

  await advance(600);

  expect(tracker.snapshot()).toBeNull();
  expect(listener).toHaveBeenCalledTimes(2);
});

it('cancels the previous timer when the year changes again within 600 ms', async () => {
  const tracker = createYearTransitionTracker();
  const listener = vi.fn();
  tracker.subscribe(listener);
  tracker.sync(2025);
  tracker.sync(2024);

  await advance(300);
  tracker.sync(2023);

  await advance(600);

  expect(tracker.snapshot()).toBeNull();
  expect(listener).toHaveBeenCalledTimes(3);
});

it('does not call a missing listener when the year changes', () => {
  const tracker = createYearTransitionTracker();
  tracker.sync(2025);

  expect(() => {
    tracker.sync(2024);
  }).not.toThrow();
});

it('does not call a missing listener when the timer fires', async () => {
  const tracker = createYearTransitionTracker();
  tracker.sync(2025);
  tracker.sync(2024);

  await advance(600);

  expect(tracker.snapshot()).toBeNull();
});

it('stops notifying and clears the timer after unsubscribing', async () => {
  const tracker = createYearTransitionTracker();
  const listener = vi.fn();
  const unsubscribe = tracker.subscribe(listener);
  tracker.sync(2025);
  tracker.sync(2024);
  unsubscribe();
  listener.mockClear();

  await advance(600);

  expect(listener).not.toHaveBeenCalled();
  expect(tracker.snapshot()).toBe(2024);
});
