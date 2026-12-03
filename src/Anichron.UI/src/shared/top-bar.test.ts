import { expect, it, vi } from 'vitest';
import { createTopBar } from './top-bar';

it('keeps Back replaced until the last leading user leaves', () => {
  const bar = createTopBar();
  const first = bar.occupy('leading', vi.fn());
  const second = bar.occupy('leading', vi.fn());

  first();
  expect(bar.backReplaced()).toBe(true);

  second();
  expect(bar.backReplaced()).toBe(false);
});

it('leaves Back alone for a trailing user, coming or going', () => {
  const bar = createTopBar();
  const trailing = bar.occupy('trailing', vi.fn());
  expect(bar.backReplaced()).toBe(false);

  const leading = bar.occupy('leading', vi.fn());
  trailing();
  expect(bar.backReplaced()).toBe(true);

  leading();
  expect(bar.backReplaced()).toBe(false);
});

it('hands a slot that attaches late to a user already waiting for it', () => {
  const bar = createTopBar();
  const listener = vi.fn();
  bar.occupy('trailing', listener);
  const slot = document.createElement('div');

  bar.attachTrailing(slot);

  expect(listener).toHaveBeenCalled();
  expect(bar.slot('trailing')).toBe(slot);
  expect(bar.slot('leading')).toBeNull();
});

it('tells a user of the leading slot when it attaches', () => {
  const bar = createTopBar();
  const listener = vi.fn();
  bar.occupy('leading', listener);
  listener.mockClear();
  const slot = document.createElement('div');

  bar.attachLeading(slot);

  expect(listener).toHaveBeenCalled();
  expect(bar.slot('leading')).toBe(slot);
});

it('stops telling a user once it leaves', () => {
  const bar = createTopBar();
  const listener = vi.fn();
  bar.occupy('trailing', listener)();

  bar.attachTrailing(document.createElement('div'));

  expect(listener).not.toHaveBeenCalled();
});
