import { http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { freedSources, keptSource, memoryUrls } from '../test/object-urls';
import { server } from '../test/server';
import { createMedia, type Media, type Wanted } from './media';
import { advance } from '../test/time';
import { askedTooOften, unanswered } from '../test/handlers/proxies';

const renewNothing = () => Promise.resolve();

let made: Media[] = [];

function tracked(...parts: Parameters<typeof createMedia>) {
  const media = createMedia(...parts);
  made.push(media);
  return media;
}

afterEach(() => {
  for (const media of made) media.unwatchLeaving();
  made = [];
});

describe('loading an image', () => {
  const url = '/api/v1/proxies/picture.webp';

  it('decodes the image at the url, without a separate request, and answers true', async () => {
    const decoded: string[] = [];
    vi.spyOn(HTMLImageElement.prototype, 'decode').mockImplementation(function (
      this: HTMLImageElement,
    ) {
      decoded.push(this.getAttribute('src') ?? '');
      return Promise.resolve();
    });

    expect(await tracked(renewNothing).loadImage(url)).toBe(true);
    expect(decoded).toEqual([url]);
  });

  it('answers false when the image cannot be decoded', async () => {
    vi.spyOn(HTMLImageElement.prototype, 'decode').mockRejectedValue(new Error('broken'));

    expect(await tracked(renewNothing).loadImage(url)).toBe(false);
  });
});

describe('downloading media', () => {
  const at = (name: string) => `/api/v1/proxies/${name}`;
  let asked: string[];
  let answers: Map<string, () => Response | Promise<Response>>;
  let aborted: string[];

  function wants(pictures: readonly string[], videos: readonly string[] = []): Wanted {
    return [
      ...pictures.map((url) => ({ url, kind: 'picture' as const })),
      ...videos.map((url) => ({ url, kind: 'video' as const })),
    ];
  }

  function downloads(renew = () => Promise.resolve()) {
    return tracked(renew, memoryUrls()).downloads;
  }

  function viewing(renew = () => Promise.resolve()) {
    const store = downloads(renew);
    return { store, viewer: store.claim('viewer') };
  }

  async function settle() {
    await advance(10);
  }

  beforeEach(() => {
    asked = [];
    aborted = [];
    answers = new Map();
    server.use(
      http.get('/api/v1/proxies/:name', ({ request }) => {
        const { pathname } = new URL(request.url);
        asked.push(pathname);
        if (askedTooOften(pathname)) return unanswered();
        request.signal.addEventListener('abort', () => {
          aborted.push(pathname);
        });
        return (answers.get(pathname) ?? (() => new HttpResponse(new Uint8Array([1, 2]))))();
      }),
    );
  });

  function held(name: string) {
    let release: (response: Response) => void = () => undefined;
    answers.set(
      at(name),
      () =>
        new Promise<Response>((resolve) => {
          release = resolve;
        }),
    );
    return (response = new HttpResponse(new Uint8Array([1]))) => {
      release(response);
    };
  }

  it('downloads one at a time, the pictures in order before the videos', async () => {
    const { store, viewer } = viewing();
    const releaseFirst = held('first');

    viewer.keep(wants([at('first'), at('second')], [at('video')]));
    await settle();
    expect(asked).toEqual([at('first')]);

    releaseFirst();
    await settle();
    expect(asked).toEqual([at('first'), at('second'), at('video')]);
    expect(store.sourceOf(at('first'))).toBe(keptSource(at('first')));
    expect(store.sourceOf(at('video'))).toBe(keptSource(at('video')));
    expect(store.snapshot().picturesSettled).toBe(true);
  });

  it('stops a later download for an earlier one that is not there yet, and downloads it again after', async () => {
    const { store, viewer } = viewing();
    held('video');
    viewer.keep(wants([at('first')], [at('video')]));
    await settle();
    expect(asked).toEqual([at('first'), at('video')]);

    viewer.keep(wants([at('first'), at('second')], [at('video')]));
    await settle();

    expect(aborted).toEqual([at('video')]);
    expect(store.sourceOf(at('second'))).toBe(keptSource(at('second')));
    expect(asked).toEqual([at('first'), at('video'), at('second'), at('video')]);
    expect(store.failed(at('video'))).toBe(false);
  });

  it('keeps the download running when nothing earlier is missing', async () => {
    const { viewer } = viewing();
    held('second');
    viewer.keep(wants([at('first'), at('second')]));
    await settle();

    viewer.keep(wants([at('first'), at('second'), at('third')]));
    await settle();

    expect(aborted).toEqual([]);
    expect(asked).toEqual([at('first'), at('second')]);
  });

  it('downloads only the picture asked for, and wants it no longer once it arrives', async () => {
    const fetching = vi.spyOn(globalThis, 'fetch');
    const store = downloads();

    expect(await store.picture(at('first'))).toBe(true);

    expect(store.sourceOf(at('first'))).toBeNull();
    expect(store.snapshot().picturesSettled).toBe(true);
    await settle();
    expect(fetching).toHaveBeenCalledOnce();
  });

  it('has its pictures settled while a video still downloads, and tells when the video arrives', async () => {
    const { store, viewer } = viewing();
    const release = held('video');

    viewer.keep(wants([at('first')], [at('video')]));
    await settle();

    expect(asked).toEqual([at('first'), at('video')]);
    expect(store.snapshot().picturesSettled).toBe(true);
    release();
    await settle();
    expect(store.snapshot().sourceOf(at('video'))).toBe(keptSource(at('video')));
  });

  it('decodes only pictures', async () => {
    const { store, viewer } = viewing();
    const decode = vi.spyOn(HTMLImageElement.prototype, 'decode');

    viewer.keep(wants([at('first')], [at('video')]));
    await settle();

    expect(store.sourceOf(at('video'))).toBe(keptSource(at('video')));
    expect(decode).toHaveBeenCalledOnce();
  });

  it.each([
    ['its type', { 'Content-Type': 'image/webp' }, 'image/webp'],
    ['no type', {}, ''],
  ])('keeps all of a download, with %s', async (_, headers, type) => {
    const blobs: Blob[] = [];
    const store = tracked(renewNothing, {
      create: (blob) => {
        blobs.push(blob);
        return 'kept';
      },
      free: () => undefined,
      isObjectUrl: () => false,
    }).downloads;
    answers.set(at('first'), () => {
      const response = new HttpResponse(
        new ReadableStream({
          start(controller) {
            controller.enqueue(new Uint8Array([1]));
            controller.enqueue(new Uint8Array([2]));
            controller.close();
          },
        }),
        { headers },
      );
      return response;
    });
    vi.spyOn(HTMLImageElement.prototype, 'decode').mockResolvedValue();

    await store.picture(at('first'));

    expect(blobs).toHaveLength(1);
    expect((blobs[0] as Blob).type).toBe(type);
    expect([...new Uint8Array(await (blobs[0] as Blob).arrayBuffer())]).toEqual([1, 2]);
  });

  it('serves a picture wanted again from the cache, and never frees it while wanted', async () => {
    const { store, viewer } = viewing();
    viewer.keep(wants([at('first')]));
    await settle();
    viewer.withdraw();
    viewer.keep(wants([at('first')]));

    for (let index = 0; index < 61; index++) {
      viewer.keep(wants([at('first'), at(`later-${String(index)}`)]));
      await settle();
    }
    viewer.keep(wants([at('first')]));

    expect(freedSources()).toEqual([keptSource(at('later-0'))]);
    expect(store.sourceOf(at('first'))).toBe(keptSource(at('first')));
  });

  it('has no source and its pictures unsettled until they arrive', async () => {
    const { store, viewer } = viewing();
    const release = held('first');

    viewer.keep(wants([at('first')]));
    await settle();

    expect(store.sourceOf(at('first'))).toBeNull();
    expect(store.snapshot().picturesSettled).toBe(false);
    release();
    await settle();
    expect(store.snapshot().picturesSettled).toBe(true);
  });

  it('answers a picture once downloaded and decoded, ahead of the rest', async () => {
    const { store, viewer } = viewing();
    const decoded: string[] = [];
    vi.spyOn(HTMLImageElement.prototype, 'decode').mockImplementation(function (
      this: HTMLImageElement,
    ) {
      decoded.push(this.getAttribute('src') ?? '');
      return Promise.resolve();
    });
    viewer.keep(wants([at('second')]));

    const loaded = store.picture(at('first'));
    await settle();

    expect(await loaded).toBe(true);
    expect(asked).toEqual([at('first'), at('second')]);
    expect(decoded).toContain(keptSource(at('first')));
    viewer.keep(wants([at('first'), at('second')]));
    expect(store.sourceOf(at('first'))).toBe(keptSource(at('first')));
    expect(asked).toEqual([at('first'), at('second')]);
  });

  it.each([
    ['refused', () => new HttpResponse(null, { status: 503 })],
    ['not sent', () => HttpResponse.error()],
  ])('fails a download the server %s, and tries it again on request', async (_, answer) => {
    const store = downloads();
    store.claim('background').keep(wants([at('first')]));
    answers.set(at('first'), answer);
    const changes = vi.fn();
    store.subscribe(changes);

    const loaded = store.picture(at('first'));
    await settle();

    expect(await loaded).toBe(false);
    expect(asked).toEqual([at('first')]);
    expect(store.failed(at('first'))).toBe(true);
    expect(store.sourceOf(at('first'))).toBeNull();
    expect(store.snapshot().picturesSettled).toBe(true);
    expect(changes).toHaveBeenCalled();

    answers.delete(at('first'));
    changes.mockClear();
    store.retry(at('first'));
    expect(changes).toHaveBeenCalledOnce();
    expect(store.snapshot().picturesSettled).toBe(false);
    await settle();
    expect(store.failed(at('first'))).toBe(false);
    expect(store.sourceOf(at('first'))).toBe(keptSource(at('first')));
    expect(asked).toEqual([at('first'), at('first')]);
  });

  it('tries nothing again for a download that has not failed', async () => {
    const { store, viewer } = viewing();
    viewer.keep(wants([at('first')]));
    await settle();

    store.retry(at('first'));
    store.retry(at('unknown'));
    await settle();

    expect(asked).toEqual([at('first')]);
  });

  it('fails a picture that cannot be decoded, and frees it', async () => {
    const { store, viewer } = viewing();
    vi.spyOn(HTMLImageElement.prototype, 'decode').mockRejectedValue(new Error('broken'));

    viewer.keep(wants([at('first')]));
    await settle();

    expect(store.failed(at('first'))).toBe(true);
    expect(freedSources()).toEqual([keptSource(at('first'))]);
  });

  it('renews the media session once on a 401 and downloads again', async () => {
    const renew = vi.fn(() => Promise.resolve());
    const store = downloads(renew);
    let refusals = 1;
    answers.set(at('first'), () =>
      refusals-- > 0
        ? new HttpResponse(null, { status: 401 })
        : new HttpResponse(new Uint8Array([1])),
    );

    expect(await store.picture(at('first'))).toBe(true);
    expect(renew).toHaveBeenCalledOnce();
    expect(asked).toEqual([at('first'), at('first')]);
  });

  it('fails a download still refused after renewing', async () => {
    const renew = vi.fn(() => Promise.resolve());
    const store = downloads(renew);
    answers.set(at('first'), () => new HttpResponse(null, { status: 401 }));

    expect(await store.picture(at('first'))).toBe(false);
    expect(renew).toHaveBeenCalledOnce();
  });

  it('aborts a download no longer kept, and moves on', async () => {
    const { store, viewer } = viewing();
    held('second');
    viewer.keep(wants([at('second'), at('third')]));
    await settle();
    const dropped = store.picture(at('second'));

    viewer.keep(wants([at('third')]));
    await settle();

    expect(aborted).toEqual([at('second')]);
    expect(freedSources()).toEqual([]);
    expect(await dropped).toBe(false);
    expect(store.sourceOf(at('second'))).toBeNull();
    expect(store.sourceOf(at('third'))).toBe(keptSource(at('third')));
  });

  it('keeps what arrived once no longer wanted, and serves it again without downloading', async () => {
    const { store, viewer } = viewing();
    viewer.keep(wants([at('first')], [at('video')]));
    await settle();

    viewer.withdraw();
    expect(store.sourceOf(at('first'))).toBeNull();
    expect(store.snapshot().sourceOf(at('first'))).toBeNull();
    expect(await store.picture(at('first'))).toBe(true);
    viewer.keep(wants([at('first')], [at('video')]));
    await settle();

    expect(store.sourceOf(at('first'))).toBe(keptSource(at('first')));
    expect(store.sourceOf(at('video'))).toBe(keptSource(at('video')));
    expect(asked).toEqual([at('first'), at('video')]);
    expect(freedSources()).toEqual([]);
  });

  it('frees the oldest beyond 60 pictures and 10 videos no longer wanted', async () => {
    const { viewer } = viewing();
    const names = (kind: string, count: number) =>
      Array.from({ length: count }, (_, index) => at(`${kind}-${String(index)}`));
    const pictures = names('picture', 61);
    const videos = names('video', 11);
    for (const [index, url] of pictures.entries()) {
      viewer.keep(wants([url], index < videos.length ? [videos[index] as string] : []));
      await settle();
    }
    viewer.withdraw();
    await settle();

    expect(freedSources()).toEqual([keptSource(at('video-0')), keptSource(at('picture-0'))]);
  });

  it('frees a download that arrives after it was dropped', async () => {
    const { store, viewer } = viewing();
    const release = held('first');
    vi.spyOn(AbortController.prototype, 'abort').mockImplementation(() => undefined);
    viewer.keep(wants([at('first')]));
    await settle();

    viewer.withdraw();
    release();
    await settle();

    expect(freedSources()).toEqual([keptSource(at('first'))]);
    expect(store.sourceOf(at('first'))).toBeNull();
  });

  it('tells its listeners of every piece that arrives, with the same snapshot', async () => {
    const { store, viewer } = viewing();
    const changes = vi.fn();
    answers.set(
      at('first'),
      () =>
        new HttpResponse(
          new ReadableStream({
            start(controller) {
              controller.enqueue(new Uint8Array([1]));
              controller.enqueue(new Uint8Array([2]));
            },
          }),
        ),
    );
    viewer.keep(wants([at('first')]));
    const before = store.snapshot();
    store.subscribe(changes);
    await settle();

    expect(changes).toHaveBeenCalledTimes(2);
    expect(store.snapshot()).toBe(before);
  });

  it('tells of what it keeps and what arrives, with a new snapshot each time, until told to stop', async () => {
    const { store, viewer } = viewing();
    const changes = vi.fn();
    const stop = store.subscribe(changes);
    const before = store.snapshot();

    viewer.keep(wants([at('first')]));
    expect(changes).toHaveBeenCalledOnce();
    const kept = store.snapshot();
    expect(kept).not.toBe(before);
    expect(kept.sourceOf(at('first'))).toBeNull();
    await settle();
    expect(changes).toHaveBeenCalledTimes(3);
    expect(store.snapshot()).not.toBe(kept);
    expect(store.snapshot().sourceOf(at('first'))).toBe(keptSource(at('first')));
    expect(kept.sourceOf(at('first'))).toBeNull();

    viewer.keep(wants([at('first')]));
    expect(changes).toHaveBeenCalledTimes(3);
    stop();
    viewer.withdraw();
    expect(changes).toHaveBeenCalledTimes(3);
  });

  it('serves only the highest rank holding a claim, and a lower one again once it withdraws', async () => {
    const store = downloads();
    const background = store.claim('background');
    const viewer = store.claim('viewer');
    const releaseThumbnail = held('thumbnail');
    background.keep(wants([at('thumbnail'), at('second')]));
    await settle();

    viewer.keep(wants([at('preview')]));
    await settle();
    expect(aborted).toEqual([at('thumbnail')]);
    expect(store.sourceOf(at('preview'))).toBe(keptSource(at('preview')));
    viewer.withdraw();
    await settle();
    releaseThumbnail();
    await settle();

    expect(asked).toEqual([at('thumbnail'), at('preview'), at('thumbnail'), at('second')]);
    expect(store.sourceOf(at('preview'))).toBeNull();
    expect(store.sourceOf(at('second'))).toBe(keptSource(at('second')));
  });

  it('keeps a lower rank waiting behind a claim that wants nothing, its pictures not counted', async () => {
    const store = downloads();
    const changes = vi.fn();
    store.subscribe(changes);
    held('thumbnail');
    store.claim('background').keep(wants([at('thumbnail')]));
    await settle();
    expect(store.snapshot().picturesSettled).toBe(false);
    changes.mockClear();

    store.claim('viewer').keep([]);
    await settle();

    expect(aborted).toEqual([at('thumbnail')]);
    expect(asked).toEqual([at('thumbnail')]);
    expect(changes).toHaveBeenCalledOnce();
    expect(store.snapshot().picturesSettled).toBe(true);
  });

  it('serves one rank in the order its claims entered it, a withdrawn one entering again at the end', async () => {
    const store = downloads();
    const waiting = store.claim('viewer');
    const first = store.claim('background');
    const second = store.claim('background');
    waiting.keep([]);
    first.keep(wants([at('a')]));
    second.keep(wants([at('b')]));
    waiting.withdraw();
    await settle();

    waiting.keep([]);
    first.withdraw();
    first.keep(wants([at('c')]));
    second.keep(wants([at('b'), at('d')]));
    waiting.withdraw();
    await settle();

    expect(asked).toEqual([at('a'), at('b'), at('d'), at('c')]);
  });

  it('wants a url while any claim wants it', async () => {
    const store = downloads();
    const viewer = store.claim('viewer');
    viewer.keep(wants([at('first')]));
    store.claim('background').keep(wants([at('first')]));
    await settle();

    viewer.withdraw();

    expect(store.sourceOf(at('first'))).toBe(keptSource(at('first')));
  });

  it('downloads a picture asked for ahead of a wait for it', async () => {
    const store = downloads();
    const releaseThumbnail = held('thumbnail');
    store.claim('background').keep(wants([at('thumbnail'), at('first')]));
    await settle();

    expect(await store.picture(at('first'))).toBe(true);

    expect(aborted).toEqual([at('thumbnail')]);
    expect(asked).toEqual([at('thumbnail'), at('first')]);
    await settle();
    expect(asked).toEqual([at('thumbnail'), at('first'), at('thumbnail')]);
    releaseThumbnail();
    expect(await store.picture(at('thumbnail'))).toBe(true);
    expect(asked).toEqual([at('thumbnail'), at('first'), at('thumbnail')]);
  });

  it('answers every picture asked for, one after the other', async () => {
    const store = downloads();

    const loaded = [store.picture(at('first')), store.picture(at('second'))];

    expect(await Promise.all(loaded)).toEqual([true, true]);
    expect(asked).toEqual([at('first'), at('second')]);
  });

  it('answers a picture that already arrived at once, holding nothing back', async () => {
    const { store, viewer } = viewing();
    viewer.keep(wants([at('first')]));
    await settle();
    viewer.withdraw();

    expect(await store.picture(at('first'))).toBe(true);
    store.claim('background').keep(wants([at('second')]));
    await settle();

    expect(asked).toEqual([at('first'), at('second')]);
  });

  it('hands a picture asked for to the viewer that keeps it, without downloading it twice', async () => {
    const { store, viewer } = viewing();
    const release = held('first');
    const loaded = store.picture(at('first'));
    await settle();

    viewer.keep(wants([at('first'), at('second')]));
    release();
    await settle();

    expect(await loaded).toBe(true);
    expect(aborted).toEqual([]);
    expect(asked).toEqual([at('first'), at('second')]);
    expect(store.sourceOf(at('first'))).toBe(keptSource(at('first')));
  });

  it('stops a picture asked for once the viewer keeps without it', async () => {
    const { store, viewer } = viewing();
    held('first');
    const loaded = store.picture(at('first'));
    await settle();

    viewer.keep(wants([at('second')]));
    await settle();

    expect(await loaded).toBe(false);
    expect(aborted).toEqual([at('first')]);
    expect(asked).toEqual([at('first'), at('second')]);
  });

  it('keeps a picture asked for ahead of a lower rank that keeps', async () => {
    const store = downloads();
    held('first');
    void store.picture(at('first'));
    await settle();

    store.claim('background').keep(wants([at('second')]));
    await settle();

    expect(aborted).toEqual([]);
    expect(asked).toEqual([at('first')]);
  });

  async function microtasks() {
    for (let turn = 0; turn < 100; turn++) await Promise.resolve();
  }

  function leave(type: string) {
    window.dispatchEvent(new Event(type));
  }

  function decodeHeld() {
    const decoding = Promise.withResolvers<undefined>();
    vi.spyOn(HTMLImageElement.prototype, 'decode').mockReturnValue(decoding.promise);
    return decoding;
  }

  describe.each(['beforeunload', 'pagehide', 'unload'])('while the page is left (%s)', (type) => {
    it('holds back a decoded picture, and publishes it once the leave is over', async () => {
      const decoding = decodeHeld();
      const { store, viewer } = viewing();
      const told = vi.fn();
      store.subscribe(told);
      viewer.keep(wants([at('first')]));
      await settle();
      told.mockClear();

      leave(type);
      decoding.resolve(undefined);
      await microtasks();
      expect(store.sourceOf(at('first'))).toBeNull();
      expect(told).not.toHaveBeenCalled();

      await advance(0);
      expect(store.sourceOf(at('first'))).toBe(keptSource(at('first')));
      expect(told).toHaveBeenCalledOnce();
    });

    it('holds back a picture that cannot be decoded, and fails it once the leave is over', async () => {
      const decoding = decodeHeld();
      const { store, viewer } = viewing();
      viewer.keep(wants([at('first')]));
      await settle();

      leave(type);
      decoding.reject(new Error('broken'));
      await microtasks();
      expect(store.failed(at('first'))).toBe(false);

      await advance(0);
      expect(store.failed(at('first'))).toBe(true);
    });

    it('starts decoding a downloaded picture only once the leave is over', async () => {
      const decode = vi.spyOn(HTMLImageElement.prototype, 'decode');
      const response = Promise.withResolvers<Response>();
      vi.spyOn(globalThis, 'fetch').mockReturnValue(response.promise);
      const { viewer } = viewing();
      viewer.keep(wants([at('first')]));
      await microtasks();

      leave(type);
      response.resolve(new Response(new Uint8Array([1])));
      await microtasks();
      expect(decode).not.toHaveBeenCalled();

      await advance(0);
      expect(decode).toHaveBeenCalledOnce();
    });
  });

  it('holds nothing back once a leave is over, and replays only what a later leave held', async () => {
    const decoding = decodeHeld();
    const { store, viewer } = viewing();
    const told = vi.fn();
    store.subscribe(told);
    viewer.keep(wants([at('first')]));
    await settle();
    leave('beforeunload');
    decoding.resolve(undefined);
    await advance(0);

    viewer.keep(wants([at('first'), at('second')]));
    await settle();
    expect(store.sourceOf(at('second'))).toBe(keptSource(at('second')));

    told.mockClear();
    leave('beforeunload');
    await advance(0);
    expect(told).not.toHaveBeenCalled();
  });

  it('publishes a decoded picture at once when the page is not being left', async () => {
    const decoding = decodeHeld();
    const { store, viewer } = viewing();
    viewer.keep(wants([at('first')]));
    await settle();

    decoding.resolve(undefined);
    await microtasks();
    expect(store.sourceOf(at('first'))).toBe(keptSource(at('first')));
  });

  it('no longer holds anything back once it stops watching the page', async () => {
    const decoding = decodeHeld();
    const media = tracked(renewNothing, memoryUrls());
    media.unwatchLeaving();
    const viewer = media.downloads.claim('viewer');
    viewer.keep(wants([at('first')]));
    await settle();

    leave('pagehide');
    decoding.resolve(undefined);
    await microtasks();
    expect(media.downloads.sourceOf(at('first'))).toBe(keptSource(at('first')));
  });

  it('renews once for a url, and for nothing the browser shows from an object url', async () => {
    const renew = vi.fn(() => Promise.resolve());
    const media = tracked(renew);

    expect(await media.renewOnce()('blob:http://localhost/1')).toBe(false);
    expect(renew).not.toHaveBeenCalled();
    expect(await media.renewOnce()('/api/v1/proxies/1/preview')).toBe(true);
    expect(renew).toHaveBeenCalledOnce();
  });

  it('makes object urls in the browser and revokes them', async () => {
    const create = vi
      .spyOn(URL, 'createObjectURL')
      .mockImplementation(() => `blob:${String(create.mock.calls.length)}`);
    const revoke = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => undefined);
    const store = tracked(() => Promise.resolve()).downloads;
    const viewer = store.claim('viewer');

    viewer.keep(wants([at('first')]));
    await settle();
    expect(store.sourceOf(at('first'))).toBe('blob:1');
    expect(create.mock.calls[0]?.[0]).toBeInstanceOf(Blob);
    viewer.withdraw();
    for (let index = 0; index < 60; index++) await store.picture(at(`later-${String(index)}`));
    expect(revoke.mock.calls).toEqual([['blob:1']]);
  });
});
