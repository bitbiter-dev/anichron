import { afterEach, expect, it, vi } from 'vitest';
import { memory, proxyPath } from '../test/handlers/flashbacks';
import { advance } from '../test/time';
import { createBrowsing, wantedOf } from './browsing';

const photo = (id: string) => memory(id, 2019);
const unready = (id: string) =>
  memory(id, 2019, {
    proxies: { thumbnail: null, preview: null, compactPreview: null, video: null },
  });
const video = (id: string) =>
  memory(id, 2019, {
    mediaType: 'Video',
    proxies: {
      thumbnail: null,
      preview: proxyPath(id, 'preview'),
      compactPreview: null,
      video: proxyPath(id, 'video'),
    },
  });
const live = (id: string) => memory(id, 2019, { livePhotoVideoUrl: `motion/${id}` });

let stops: (() => void)[] = [];

afterEach(() => {
  for (const stop of stops) stop();
  stops = [];
});

function browse(memories: ReturnType<typeof memory>[], start = 0, decoded = true) {
  const browsing = createBrowsing(
    memories,
    start,
    () => undefined,
    () => decoded,
  );
  stops.push(browsing.subscribe(() => undefined));
  return browsing;
}

it('starts on the last memory when asked for one past it', () => {
  const browsing = browse([photo('a'), photo('b')], 5);

  expect(browsing.state()).toMatchObject({ index: 1, id: 'b' });
});

it('moves back onto the last memory when the list shrinks under it', () => {
  const browsing = browse([photo('a'), photo('b'), photo('c')], 2);
  const { visit } = browsing.state();

  browsing.list([photo('a'), photo('b')]);

  expect(browsing.state()).toMatchObject({ index: 1, id: 'b' });
  expect(browsing.state().visit).not.toBe(visit);
});

it('starts a new visit when the memory under it changes, and keeps it when it does not', () => {
  const browsing = browse([photo('a'), photo('b'), photo('c')], 1);
  const { visit } = browsing.state();

  browsing.list([photo('a'), photo('b')]);
  expect(browsing.state().visit).toBe(visit);
  browsing.list([photo('a'), photo('c')]);

  expect(browsing.state()).toMatchObject({ index: 1, id: 'c' });
  expect(browsing.state().visit).not.toBe(visit);
});

it('tells every listener about a move until it stops', () => {
  const browsing = createBrowsing(
    [photo('a'), photo('b'), photo('c')],
    0,
    () => undefined,
    () => true,
  );
  const own = vi.fn();
  stops.push(browsing.subscribe(own));
  const other = vi.fn();
  const stop = browsing.subscribe(other);
  browsing.next();
  expect(other).toHaveBeenCalledOnce();

  stop();
  own.mockClear();
  browsing.next();

  expect(other).toHaveBeenCalledOnce();
  expect(own).toHaveBeenCalledOnce();
});

it('still ends the resumed moment when listened to again with the same list', async () => {
  const memories = [video('a'), photo('b')];
  const browsing = createBrowsing(
    memories,
    0,
    () => undefined,
    () => true,
  );
  browsing.subscribe(() => undefined)();
  browsing.togglePause();
  browsing.togglePause();

  stops.push(browsing.subscribe(() => undefined));
  browsing.list([...memories]);
  await advance(250);

  expect(browsing.state().resumed).toBe(false);
});

it('ends the resumed moment while anyone still listens', async () => {
  const browsing = browse([video('a')]);
  const stop = browsing.subscribe(() => undefined);
  browsing.togglePause();
  browsing.togglePause();

  stop();
  await advance(250);

  expect(browsing.state().resumed).toBe(false);
});

it('tells a new listener nothing while nothing changes', async () => {
  const browsing = browse([video('a')]);
  const listener = vi.fn();
  stops.push(browsing.subscribe(listener));

  await advance(1000);

  expect(listener).not.toHaveBeenCalled();
});

it('starts no resumed moment while nobody listens', async () => {
  const browsing = browse([video('a')]);
  browsing.togglePause();
  for (const stop of stops) stop();
  stops = [];

  browsing.togglePause();
  await advance(1000);

  expect(browsing.state().resumed).toBe(true);
});

it('moves without anyone listening', () => {
  const browsing = createBrowsing(
    [photo('a'), photo('b')],
    0,
    () => undefined,
    () => true,
  );

  browsing.next();

  expect(browsing.state().id).toBe('b');
});

it('never blocks the keys', () => {
  expect(browse([photo('a')]).keysBlocked()).toBe(false);
});

it('stops at either end', () => {
  const browsing = browse([photo('a'), photo('b')]);

  expect([browsing.has('previous'), browsing.has('next')]).toEqual([false, true]);
  browsing.previous();
  expect(browsing.state().id).toBe('a');
  browsing.next();
  browsing.next();

  expect(browsing.state().id).toBe('b');
  expect([browsing.has('previous'), browsing.has('next')]).toEqual([true, false]);
});

it('arrives on a memory unpaused, not ended, unbuffered and not yet playable', () => {
  const browsing = browse([video('a'), video('b')]);
  browsing.mediaCanPlay();
  browsing.mediaPlaying(browsing.state().visit);
  browsing.mediaWaiting(browsing.state().visit);
  browsing.togglePause();
  browsing.togglePause();
  browsing.mediaEnded(browsing.state().visit);

  browsing.next();

  expect(browsing.state()).toMatchObject({
    load: 'loading',
    canPlay: false,
    buffering: false,
    paused: false,
    ended: false,
    resumed: false,
    playsMedia: true,
  });
});

it('arrives unpaused on the next memory after pausing a video', () => {
  const browsing = browse([video('a'), video('b')]);
  browsing.togglePause();

  browsing.next();

  expect(browsing.state()).toMatchObject({ index: 1, paused: false, playsMedia: true });
});

it('opens neither paused nor resumed', () => {
  expect(browse([video('a')]).state()).toMatchObject({ paused: false, resumed: false });
});

it('is resumed for a moment after a video plays on', async () => {
  const browsing = browse([video('a')]);
  browsing.togglePause();
  expect(browsing.state()).toMatchObject({ paused: true, resumed: false, playsMedia: false });

  browsing.togglePause();
  await advance(249);
  expect(browsing.state().resumed).toBe(true);
  await advance(1);

  expect(browsing.state().resumed).toBe(false);
});

it('counts the moment from the latest play', async () => {
  const browsing = browse([video('a')]);
  browsing.togglePause();
  browsing.togglePause();
  await advance(100);
  browsing.togglePause();
  await advance(50);
  browsing.togglePause();

  await advance(200);

  expect(browsing.state().resumed).toBe(true);
});

it('stays resumed once nobody listens', async () => {
  const browsing = browse([video('a')]);
  browsing.togglePause();
  browsing.togglePause();

  for (const stop of stops) stop();
  await advance(1000);

  expect(browsing.state().resumed).toBe(true);
});

it('pauses only a video on a middle tap, and replays one that ended', () => {
  const browsing = browse([photo('a'), video('b')]);

  browsing.middle();
  expect(browsing.state().paused).toBe(false);
  browsing.next();
  browsing.middle();
  expect(browsing.state()).toMatchObject({ paused: true, playsMedia: false });
  browsing.middle();
  const { visit } = browsing.state();
  browsing.mediaEnded(visit);
  expect(browsing.state()).toMatchObject({ ended: true, playsMedia: false });
  browsing.middle();

  expect(browsing.state()).toMatchObject({ ended: false, paused: false, playsMedia: true });
  expect(browsing.state().visit).not.toBe(visit);
});

it('ignores the end of a video it moved on from', () => {
  const browsing = browse([video('a'), video('b')]);
  const { visit } = browsing.state();
  browsing.next();

  browsing.mediaEnded(visit);

  expect(browsing.state().ended).toBe(false);
});

it('takes no hold while dragged, and lets go of one once dragged', () => {
  const browsing = browse([video('a')]);
  browsing.hold();
  expect(browsing.state()).toMatchObject({ held: true, playsMedia: false });

  browsing.drag();
  expect(browsing.state().held).toBe(false);
  browsing.hold();
  expect(browsing.state().held).toBe(false);
  browsing.dragEnd();
  browsing.hold();
  expect(browsing.state().held).toBe(true);
  browsing.release();

  expect(browsing.state().held).toBe(false);
});

it('toggles sound only on a memory with sound', () => {
  const browsing = browse([photo('a'), video('b')]);

  browsing.toggleSound();
  expect(browsing.state().muted).toBe(true);
  browsing.next();
  browsing.toggleSound();

  expect(browsing.state().muted).toBe(false);
});

it('plays a Live Photo from its button only once its still is shown', () => {
  const loading = browse([live('a')], 0, false);
  loading.replay();
  expect(loading.state().play).toEqual({ state: 'still' });

  const browsing = browse([photo('a'), video('b'), live('c')]);
  browsing.replay();
  expect(browsing.state().play).toEqual({ state: 'still' });
  browsing.next();
  browsing.mediaPlaying(browsing.state().visit);
  browsing.replay();
  expect(browsing.state().play).toEqual({ state: 'still' });
  browsing.next();
  const { playId } = browsing.state();
  browsing.livePlaying();
  expect(browsing.state().play).toEqual({ state: 'still' });
  browsing.replay();

  expect(browsing.state().play).toEqual({ state: 'loading', by: 'button' });
  expect(browsing.state().playId).not.toBe(playId);
  browsing.livePlaying();
  expect(browsing.state().play).toEqual({ state: 'playing', by: 'button' });
  browsing.liveEnded();
  expect(browsing.state().play).toEqual({ state: 'still' });
});

it('settles only the visit it is on', () => {
  const browsing = browse([photo('a'), photo('b')], 0, false);
  const { visit } = browsing.state();
  browsing.next();

  browsing.mediaReady(visit);
  browsing.mediaFailed(visit);
  expect(browsing.state().load).toBe('loading');
  browsing.mediaReady(browsing.state().visit);
  expect(browsing.state().load).toBe('shown');
  browsing.mediaReady(browsing.state().visit);

  expect(browsing.state().load).toBe('shown');
});

it('buffers a video only once it plays, on the visit it is on', () => {
  const browsing = browse([video('a'), video('b')]);
  const first = browsing.state().visit;
  browsing.next();
  const { visit } = browsing.state();

  browsing.mediaWaiting(visit);
  expect(browsing.state().buffering).toBe(false);
  browsing.mediaPlaying(visit);
  expect(browsing.state().load).toBe('shown');
  browsing.mediaWaiting(first);
  expect(browsing.state().buffering).toBe(false);
  browsing.mediaWaiting(visit);
  expect(browsing.state().buffering).toBe(true);
  browsing.mediaPlaying(visit);
  expect(browsing.state().buffering).toBe(false);
  browsing.mediaWaiting(visit);
  browsing.mediaFailed(visit);

  expect(browsing.state()).toMatchObject({ load: 'failed', buffering: false });
  browsing.mediaReady(visit);
  expect(browsing.state().load).toBe('failed');
});

it('marks a video playable', () => {
  const browsing = browse([video('a')]);

  browsing.mediaCanPlay();

  expect(browsing.state().canPlay).toBe(true);
});

it('wants the previews of the memory and its neighbours, and the video of a Live Photo', () => {
  const memories = [unready('a'), live('b'), photo('c')];
  const browsing = browse(memories, 1);

  expect(wantedOf(browsing.state(), memories)).toEqual([
    { url: proxyPath('b', 'preview'), kind: 'picture' },
    { url: proxyPath('c', 'preview'), kind: 'picture' },
    { url: 'motion/b', kind: 'video' },
  ]);
  browsing.next();
  expect(wantedOf(browsing.state(), memories)).toEqual([
    { url: proxyPath('c', 'preview'), kind: 'picture' },
    { url: proxyPath('b', 'preview'), kind: 'picture' },
  ]);
});
