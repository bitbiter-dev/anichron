import { expect, it, vi } from 'vitest';
import { advance } from '../../test/time';
import { createStory } from './story';

it('stops waiting for a picture to load once nobody listens', async () => {
  const story = createStory(
    [[{ kind: 'picture', durationSeconds: null }]],
    0,
    () => undefined,
    () => false,
    () => undefined,
    () => false,
  );
  const stop = story.subscribe(() => undefined);

  stop();
  await advance(60_000);

  expect(story.state().load).toBe('loading');
});

function liveStory() {
  const story = createStory(
    [[{ kind: 'live', durationSeconds: null }]],
    0,
    () => undefined,
    () => true,
    () => undefined,
    () => false,
  );
  return { story, stop: story.subscribe(() => undefined) };
}

it('takes no hold while the track is dragged', () => {
  const { story, stop } = liveStory();

  story.drag();
  story.hold();

  stop();
  expect(story.state()).toMatchObject({ held: false, play: { state: 'still' } });
});

it('lets go of a hold once the track is dragged', () => {
  const { story, stop } = liveStory();
  story.hold();
  expect(story.state()).toMatchObject({ held: true, play: { state: 'loading', by: 'hold' } });

  story.drag();

  stop();
  expect(story.state()).toMatchObject({ held: false, play: { state: 'still' } });
});

it('keeps a Live Photo its button plays when the track is dragged', () => {
  const { story, stop } = liveStory();
  story.replay();

  story.drag();

  stop();
  expect(story.state().play).toEqual({ state: 'loading', by: 'button' });
});

it('stops a Live Photo its button is still loading once the story ends on it', async () => {
  const { story, stop } = liveStory();
  story.replay();
  expect(story.state().play).toEqual({ state: 'loading', by: 'button' });

  await advance(5000);

  stop();
  expect(story.state()).toMatchObject({ ended: true, play: { state: 'still' } });
});

it('tells its listener nothing while a memory plays', async () => {
  const { story, stop } = liveStory();
  stop();
  const listener = vi.fn();
  const stopListening = story.subscribe(listener);

  await advance(4000);

  stopListening();
  expect(story.state().running).toBe(true);
  expect(listener).not.toHaveBeenCalled();
});

const picture = { kind: 'picture', durationSeconds: null } as const;

function seenStory(kinds: Parameters<typeof createStory>[0]) {
  const seen = vi.fn();
  const story = createStory(
    kinds,
    0,
    () => undefined,
    () => true,
    seen,
    () => false,
  );
  return { story, seen };
}

it('marks the day seen once, when the story shows its last memory', () => {
  const { story, seen } = seenStory([[picture], [picture, picture]]);
  const stop = story.subscribe(() => undefined);

  story.next();
  expect(seen).not.toHaveBeenCalled();
  story.next();
  expect(seen).toHaveBeenCalledTimes(1);
  story.previous();
  story.next();

  stop();
  expect(seen).toHaveBeenCalledTimes(1);
});

it('marks a day that starts on its last memory once something listens, and only once', () => {
  const { story, seen } = seenStory([[picture]]);
  expect(seen).not.toHaveBeenCalled();

  story.subscribe(() => undefined)();
  const stop = story.subscribe(() => undefined);

  stop();
  expect(seen).toHaveBeenCalledTimes(1);
});

it('marks nothing while nobody listens, even as the story changes', () => {
  const { story, seen } = seenStory([[picture]]);

  story.hold();
  story.release();

  expect(seen).not.toHaveBeenCalled();
});

it('leaves a day unseen while the story is short of its last memory', () => {
  const { story, seen } = seenStory([[picture, picture]]);

  story.subscribe(() => undefined)();

  expect(seen).not.toHaveBeenCalled();
});

it('marks the day seen once the memories after the shown one are hidden', () => {
  const { story, seen } = seenStory([[picture, picture]]);
  const stop = story.subscribe(() => undefined);

  story.hide({ group: 0, memory: 1 });

  stop();
  expect(seen).toHaveBeenCalledTimes(1);
});

it('leaves no timer behind once nobody listens, after turning to another year', () => {
  const story = createStory(
    [[{ kind: 'picture', durationSeconds: null }], [{ kind: 'picture', durationSeconds: null }]],
    0,
    () => undefined,
    () => true,
    () => undefined,
    () => false,
  );
  const stop = story.subscribe(() => undefined);
  story.nextGroup();

  stop();

  expect(vi.getTimerCount()).toBe(0);
});
