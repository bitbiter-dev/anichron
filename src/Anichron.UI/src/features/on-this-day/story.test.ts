import { expect, it } from 'vitest';
import { advance } from '../../test/time';
import { createStory } from './story';

it('stops waiting for a picture to load once nobody listens', async () => {
  const story = createStory(
    [[{ kind: 'picture', durationSeconds: null }]],
    0,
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
