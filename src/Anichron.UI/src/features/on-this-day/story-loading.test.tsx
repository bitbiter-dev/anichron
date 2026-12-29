import { fireEvent, screen, within, waitFor } from '@testing-library/react';
import { encode } from 'blurhash';
import { http, HttpResponse } from 'msw';
import { act } from 'react';
import { beforeEach, describe, expect, it, type MockInstance, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { paintsBlurhashes, type Painted } from '../../test/canvas';
import { interactionAnswers } from '../../test/handlers/assets';
import { miraSession, problemResponse, refreshRespondsWith } from '../../test/handlers/auth';
import { memory, proxyPath, yearGroup } from '../../test/handlers/flashbacks';
import { proxyAnswers } from '../../test/handlers/proxies';
import { renderApp } from '../../test/render-app';
import { server } from '../../test/server';
import { advance, user } from '../../test/time';
import {
  answerNextPreview,
  ids,
  preview,
  thumbnail,
  flashback,
  story,
  button,
  showing,
  pushLands,
  failure,
  middle,
  onScreen,
  segment,
  picture,
  shown,
  openStory,
  serveThreeYears,
  previewsNotPrefetched,
  clip,
  film,
} from '../../test/story';

beforeEach(serveThreeYears);

describe('a memory loading', () => {
  beforeEach(() => {
    previewsNotPrefetched();
  });

  async function loadingSecond() {
    const rendered = await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(button('Next'));
    return rendered;
  }

  it('fails a picture that has not arrived after 10 s, and moves on 5 s later', async () => {
    const { container } = await loadingSecond();

    await advance(9999);
    expect(within(story()).queryByText(failure)).toBeNull();
    await advance(1);
    expect(within(story()).getByText(failure)).toBeVisible();
    expect(picture()).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('shows a failed memory for 5 s before moving on', async () => {
    await loadingSecond();
    await advance(10_000);

    await advance(4999);
    expect(within(story()).getByText(failure)).toBeVisible();
    await advance(1);
    expect(within(story()).queryByText(failure)).toBeNull();
    expect(await shown()).toBe(preview(ids.a2023));
  });

  it('fails a picture the server refuses at once, and moves on 5 s later', async () => {
    server.use(
      proxyAnswers([], (url) =>
        url === preview(ids.b2025) ? new HttpResponse(null, { status: 503 }) : undefined,
      ),
    );
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(button('Next'));
    await advance(0);

    expect(within(story()).getByText(failure)).toBeVisible();
    expect(picture()).toBeNull();
    await advance(4999);
    expect(within(story()).getByText(failure)).toBeVisible();
    await advance(1);
    expect(await shown()).toBe(preview(ids.a2023));
  });

  it('downloads a failed picture again when the story comes back to it', async () => {
    let refusing = true;
    server.use(
      proxyAnswers([], (url) =>
        url === preview(ids.b2025) && refusing
          ? new HttpResponse(null, { status: 503 })
          : undefined,
      ),
    );
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(button('Next'));
    await advance(0);
    expect(within(story()).getByText(failure)).toBeVisible();

    refusing = false;
    await user().click(button('Previous'));
    await user().click(button('Next'));

    expect(within(story()).queryByText(failure)).toBeNull();
    expect(await shown()).toBe(preview(ids.b2025));
    await advance(5000);
    expect(await shown()).toBe(preview(ids.a2023));
  });

  it('fails a picture that breaks, without renewing the session, and moves on 5 s later', async () => {
    let refreshes = 0;
    let answeredAt = 0;
    server.use(
      refreshRespondsWith(() => {
        refreshes++;
        answeredAt = Date.now();
        return HttpResponse.json(miraSession);
      }),
    );
    await loadingSecond();
    await shown();
    vi.setSystemTime(answeredAt + miraSession.expiresIn * 800 + 1);

    fireEvent.error(picture());
    await advance(0);

    expect(refreshes).toBe(1);
    expect(within(story()).getByText(failure)).toBeVisible();
    expect(picture()).toBeNull();
    await advance(4999);
    expect(within(story()).getByText(failure)).toBeVisible();
    await advance(1);
    expect(await shown()).toBe(preview(ids.a2023));
  });

  it('stays failed when its picture arrives too late', async () => {
    await loadingSecond();

    await advance(10_000);
    answerNextPreview();
    await advance(4999);

    expect(within(story()).getByText(failure)).toBeVisible();
    expect(picture()).toBeNull();
    await advance(1);
    expect(await shown()).toBe(preview(ids.a2023));
  });

  function trickling(url: string) {
    let stream: ReadableStreamDefaultController<Uint8Array> | undefined;
    server.use(
      http.get('/api/v1/proxies/:id/:type', ({ request }) => {
        const { pathname, search } = new URL(request.url);
        if (pathname + search !== url) return undefined;
        return new HttpResponse(
          new ReadableStream<Uint8Array>({
            start(controller) {
              stream = controller;
            },
          }),
        );
      }),
    );
    return {
      async piece() {
        stream?.enqueue(new Uint8Array([1]));
        await advance(0);
      },
      async end() {
        stream?.close();
        await advance(0);
      },
    };
  }

  it('waits for a picture as long as more of it keeps arriving', async () => {
    const download = trickling(preview(ids.b2025));
    await loadingSecond();

    for (let piece = 0; piece < 5; piece++) {
      await advance(9000);
      await download.piece();
    }
    expect(within(story()).queryByText(failure)).toBeNull();
    await download.end();

    expect(await shown()).toBe(preview(ids.b2025));
  });

  it('fails a picture 10 s after the last of it arrived', async () => {
    const download = trickling(preview(ids.b2025));
    await loadingSecond();
    await advance(9000);
    await download.piece();

    await advance(9999);
    expect(within(story()).queryByText(failure)).toBeNull();
    await advance(1);
    expect(within(story()).getByText(failure)).toBeVisible();
  });

  it('downloads the picture showing ahead of one still arriving', async () => {
    trickling(preview(ids.a2021));
    await openStory('/day/2026-11-11?year=2023');
    await shown();

    await user().click(button('Previous'));

    expect(await shown()).toBe(preview(ids.b2025));
  });

  it('renews the session once on a preview refused past its renewal, and downloads it again', async () => {
    let refreshes = 0;
    let answeredAt = 0;
    let release: () => void = () => undefined;
    const refusing = new Promise<void>((resolve) => {
      release = resolve;
    });
    let asked = 0;
    server.use(
      refreshRespondsWith(() => {
        refreshes++;
        answeredAt = Date.now();
        return HttpResponse.json(miraSession);
      }),
      proxyAnswers([], async (url) => {
        if (url !== preview(ids.b2025) || ++asked > 1) return undefined;
        await refusing;
        return problemResponse(401, 'unauthorized');
      }),
    );
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    vi.setSystemTime(answeredAt + miraSession.expiresIn * 800 + 1);

    release();
    await user().click(button('Next'));

    expect(await shown()).toBe(preview(ids.b2025));
    expect(refreshes).toBe(2);
    expect(asked).toBe(2);
  });

  it('gives each memory its own 10 s to arrive', async () => {
    await openStory('/day/2026-11-11?year=2025');

    await user().click(button('Next'));
    await advance(9999);

    expect(within(story()).queryByText(failure)).toBeNull();
    await advance(1);
    expect(within(story()).getByText(failure)).toBeVisible();
  });

  it('stops the 10 s to arrive while paused, and keeps the time left', async () => {
    await loadingSecond();

    await advance(4000);
    await user().click(button('Pause'));
    await advance(30_000);
    expect(within(story()).queryByText(failure)).toBeNull();
    await user().click(button('Play'));
    await advance(5999);
    expect(within(story()).queryByText(failure)).toBeNull();
    await advance(1);
    expect(within(story()).getByText(failure)).toBeVisible();
  });

  it('stops the 10 s to arrive while held', async () => {
    await loadingSecond();

    await advance(3500);
    const pointer = user();
    await pointer.pointer({ keys: '[MouseLeft>]', target: middle() });
    await advance(30_000);
    expect(within(story()).queryByText(failure)).toBeNull();
    await pointer.pointer({ keys: '[/MouseLeft]', target: middle() });
    await advance(5999);
    expect(within(story()).queryByText(failure)).toBeNull();
    await advance(1);
    expect(within(story()).getByText(failure)).toBeVisible();
  });

  it('fills the progress segment while a failed memory shows', async () => {
    await loadingSecond();
    expect(segment(1).style.animationPlayState).toBe('paused');

    await advance(10_000);

    expect(segment(1).getAttribute('data-state')).toBe('playing');
    expect(segment(1).style.animationPlayState).toBe('running');
  });

  it('stops waiting for a picture once closed', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2021');
    await shown();
    await user().click(button('Next'));

    fireEvent.click(screen.getByRole('button', { name: 'Close' }));
    await advance(0);
    const closed = router.history.location.state.__TSR_key;
    await advance(15_000);

    expect(router.history.location.state.__TSR_key).toBe(closed);
  });
});

describe('the next memories', () => {
  const preloading = () =>
    [...story().querySelectorAll('video[preload="auto"]')].map((video) =>
      video.getAttribute('src'),
    );
  let received: string[];
  let decoded: string[];
  let decode: MockInstance<HTMLImageElement['decode']>;
  let answer: (url: string) => Response | Promise<undefined> | undefined;

  async function arrived(...urls: string[]) {
    await waitFor(() => {
      expect(decoded).toEqual(urls);
    });
    expect(received).toEqual(urls);
  }

  function record(image: HTMLImageElement) {
    const src = (image.getAttribute('src') ?? '').replace(/^memory:/, '');
    if (!image.isConnected && received.includes(src)) decoded.push(src);
  }

  function holdOne(url: string) {
    let release: () => void = () => undefined;
    const until = new Promise<void>((resolve) => {
      release = resolve;
    });
    const before = answer;
    answer = (asked) => (asked === url ? until.then(() => undefined) : before(asked));
    return release;
  }

  beforeEach(() => {
    received = [];
    decoded = [];
    answer = () => undefined;
    decode = vi.spyOn(HTMLImageElement.prototype, 'decode');
    decode.mockImplementation(function (this: HTMLImageElement) {
      record(this);
      return Promise.resolve();
    });
    server.use(proxyAnswers(received, (url) => answer(url)));
  });

  it("downloads the memory showing, then the next two memories' previews, across a year group's end", async () => {
    await openStory('/day/2026-11-11?year=2025');

    await arrived(preview(ids.a2025), preview(ids.b2025), preview(ids.a2023));
    fireEvent.click(button('Next'));
    await shown();

    await arrived(preview(ids.a2025), preview(ids.b2025), preview(ids.a2023), preview(ids.a2021));
  });

  it('downloads ahead of a later year group the memories after it, then the one before it', async () => {
    await openStory('/day/2026-11-11?year=2023');

    await arrived(preview(ids.a2023), preview(ids.a2021), preview(ids.b2021), preview(ids.b2025));
  });

  it('downloads each preview once, however often the story passes it, and after it reopens', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2025');
    await shown();
    fireEvent.click(button('Next'));
    await shown();
    fireEvent.click(button('Previous'));
    await shown();
    fireEvent.click(button('Next'));
    await shown();
    await arrived(preview(ids.a2025), preview(ids.b2025), preview(ids.a2023), preview(ids.a2021));

    fireEvent.click(button('Close'));
    await advance(0);
    await act(() =>
      router.navigate({
        to: '/day/$date',
        params: { date: '2026-11-11' },
        search: { year: 2025 },
      }),
    );
    await shown();

    const previews = [
      preview(ids.a2025),
      preview(ids.b2025),
      preview(ids.a2023),
      preview(ids.a2021),
    ];
    const isPreview = (url: string) => url.includes('/preview?');
    await waitFor(() => {
      expect(decoded.filter(isPreview)).toEqual(previews);
    });
    expect(received.filter(isPreview)).toEqual(previews);
    expect(received.filter((url) => !isPreview(url))).toEqual([
      thumbnail(ids.b2025),
      thumbnail(ids.a2023),
      thumbnail(ids.a2021),
      thumbnail(ids.b2021),
    ]);
  });

  it('downloads ahead of a failed memory too', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await advance(10_000);

    await arrived(preview(ids.a2025), preview(ids.b2025), preview(ids.a2023));
  });

  it('downloads ahead of a memory without a preview at once, and skips one ahead', async () => {
    const bare = { thumbnail: null, preview: null, compactPreview: null, video: null };
    flashback.years = [
      yearGroup(2025, memory(ids.a2025, 2025, { proxies: bare })),
      yearGroup(2023, memory(ids.a2023, 2023, { proxies: bare }), memory(ids.b2025, 2023)),
    ];
    renderApp('/day/2026-11-11?year=2025');

    await arrived(preview(ids.b2025));
  });

  it('skips a hidden memory', async () => {
    server.use(interactionAnswers([]));
    await openStory('/day/2026-11-11?year=2025');
    fireEvent.click(button('Next'));
    fireEvent.click(button('Hide'));
    await shown();

    await arrived(
      preview(ids.a2025),
      preview(ids.b2025),
      preview(ids.a2023),
      preview(ids.a2021),
      preview(ids.b2021),
    );
  });

  it('decodes a preview only once all of it has arrived, and downloads the next only then', async () => {
    let finish: () => void = () => undefined;
    answer = (url) => {
      if (url !== preview(ids.b2025)) return undefined;
      const body = new ReadableStream({
        start(controller) {
          controller.enqueue(new Uint8Array([1]));
          finish = () => {
            controller.close();
          };
        },
      });
      return new Response(body);
    };
    await openStory('/day/2026-11-11?year=2025');
    await waitFor(() => {
      expect(received).toEqual([preview(ids.a2025), preview(ids.b2025)]);
    });
    await advance(0);
    expect(decoded).toEqual([preview(ids.a2025)]);

    finish();

    await arrived(preview(ids.a2025), preview(ids.b2025), preview(ids.a2023));
  });

  it('preloads only the next video, within the next two memories, once their previews arrived, and keeps it while moving', async () => {
    flashback.years = [
      yearGroup(2025, memory(ids.a2025, 2025), memory(ids.b2025, 2025), memory(ids.c2025, 2025)),
      yearGroup(2023, film(ids.a2023, 2023), film(ids.a2021, 2023)),
    ];
    const held = holdOne(preview(ids.a2023));
    await openStory('/day/2026-11-11?year=2025');
    expect(preloading()).toEqual([]);
    fireEvent.click(button('Next'));
    await advance(0);
    expect(preloading()).toEqual([]);

    held();
    await waitFor(() => {
      expect(preloading()).toEqual([clip(ids.a2023)]);
    });
    const preloaded = story().querySelector('video[preload="auto"]');
    fireEvent.click(button('Next'));
    await advance(0);

    expect(preloading()).toEqual([clip(ids.a2023)]);
    expect(story().querySelector('video[preload="auto"]')).toBe(preloaded);
  });

  it('downloads only the cover of a burst ahead, not its frames', async () => {
    const burstId = '0199a1b2-c3d4-7e5f-8a9b-0000000b0000';
    flashback.years = [
      yearGroup(
        2025,
        memory(ids.a2025, 2025),
        memory(ids.b2025, 2025, { burst: { burstId, isCover: true, count: 8 } }),
      ),
    ];
    const frames = vi.fn();
    server.use(http.get('/api/v1/bursts/:burstId/assets', frames));
    await openStory('/day/2026-11-11?year=2025');

    await arrived(preview(ids.a2025), preview(ids.b2025));
    expect(frames).not.toHaveBeenCalled();
  });
});

describe('a blurhash', () => {
  const plum = [200, 40, 90, 255];
  const solid = (colour: number[]) =>
    encode(new Uint8ClampedArray(Array.from({ length: 16 }, () => colour).flat()), 4, 4, 1, 1);
  let painted: Painted[];
  const canvas = () => onScreen('canvas') as HTMLCanvasElement | null;

  beforeEach(() => {
    painted = [];
    paintsBlurhashes((image, x, y) => {
      expect([x, y]).toEqual([0, 0]);
      painted.push(image);
    });
  });

  const withBlurhash = (overrides: Parameters<typeof memory>[2] = {}) => {
    flashback.years = [
      yearGroup(2025, memory(ids.a2025, 2025, { blurhash: solid(plum), ...overrides })),
      yearGroup(2023, memory(ids.a2023, 2023, { blurhash: solid(plum) })),
    ];
  };

  const lastPainted = () => painted.at(-1) as (typeof painted)[number];
  const pixels = (image: (typeof painted)[number]) =>
    Array.from({ length: image.width * image.height }, (_, pixel) => [
      ...image.data.slice(pixel * 4, pixel * 4 + 4),
    ]);

  it('shows behind a picture until it is decoded', async () => {
    withBlurhash();
    const { container } = await openStory('/day/2026-11-11?year=2025');

    expect(canvas()?.compareDocumentPosition(picture())).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
    expect([canvas()?.width, canvas()?.height]).toEqual([32, 24]);
    const image = lastPainted();
    expect([image.width, image.height]).toEqual([32, 24]);
    expect(new Set(pixels(image).map(String))).toEqual(new Set([String(plum)]));
    expect(await axeResults(container)).toHaveNoViolations();

    await shown();
    expect(canvas()).toBeNull();
  });

  it.each([
    [3024, 4032, [24, 32]],
    [4000, 10, [32, 1]],
    [null, null, [32, 32]],
  ])('keeps the shape of a %s × %s picture', async (width, height, size) => {
    withBlurhash({ width, height });
    await openStory('/day/2026-11-11?year=2025');

    expect([canvas()?.width, canvas()?.height]).toEqual(size);
  });

  describe('of a memory whose preview was fetched ahead', () => {
    const live = {
      livePhotoVideoUrl: proxyPath('0199a1b2-c3d4-7e5f-8a9b-00000000a0e1', 'video'),
    };
    const burst = { burst: { burstId: ids.c2025, isCover: true, count: 2 } };
    let received: string[];

    function threeYears(overrides: Parameters<typeof memory>[2] = {}) {
      flashback.years = [
        yearGroup(2025, memory(ids.a2025, 2025, { blurhash: solid(plum) })),
        yearGroup(2023, memory(ids.a2023, 2023, { blurhash: solid(plum), ...overrides })),
        yearGroup(2021, memory(ids.a2021, 2021, { blurhash: solid(plum) })),
      ];
    }

    async function openFetchingAhead() {
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      fireEvent.click(button('Pause'));
      await waitFor(() => {
        expect(received.filter((url) => url.includes('/preview?'))).toEqual([
          preview(ids.a2025),
          preview(ids.a2023),
          preview(ids.a2021),
        ]);
      });
      await advance(0);
      fireEvent.click(button('Play'));
      painted = [];
    }

    beforeEach(() => {
      received = [];
      server.use(proxyAnswers(received));
    });

    it('is never shown when the timer moves on to it, which then shows for 5 s', async () => {
      threeYears();
      await openFetchingAhead();

      await advance(5000);
      expect(showing()).toBe(preview(ids.a2023));
      expect(canvas()).toBeNull();
      expect(painted).toEqual([]);

      await pushLands();
      await advance(4999);
      expect(showing()).toBe(preview(ids.a2023));
      await advance(1);
      expect(showing()).toBe(preview(ids.a2021));
      expect(painted).toEqual([]);
    });

    it.each([
      ['a photo', {}],
      ['a Live Photo', live],
      ['a burst', burst],
    ])('is never shown when a tap moves on to %s', async (_, overrides) => {
      threeYears(overrides);
      await openFetchingAhead();

      fireEvent.click(button('Next'));
      await advance(0);

      expect(showing()).toBe(preview(ids.a2023));
      expect(canvas()).toBeNull();
      expect(painted).toEqual([]);
    });

    it.each([
      ['refused', () => new HttpResponse(null, { status: 503 })],
      ['not sent', () => HttpResponse.error()],
    ])('is shown for a memory whose preview was %s ahead', async (_, answer) => {
      let refusing = true;
      server.use(
        proxyAnswers([], (url) => {
          if (url !== preview(ids.a2023) || !refusing) return undefined;
          refusing = false;
          return answer();
        }),
      );
      threeYears();
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await advance(0);

      fireEvent.click(button('Next'));
      await advance(0);

      expect(canvas()).not.toBeNull();
      expect(await shown()).toBe(preview(ids.a2023));
    });

    it('still waits for a video to play', async () => {
      threeYears({
        mediaType: 'Video',
        durationSeconds: 12,
        proxies: {
          thumbnail: proxyPath(ids.a2023, 'thumbnail'),
          preview: proxyPath(ids.a2023, 'preview'),
          compactPreview: null,
          video: proxyPath(ids.a2023, 'video'),
        },
      });
      await openFetchingAhead();

      fireEvent.click(button('Next'));
      await advance(0);

      expect(canvas()).not.toBeNull();
      expect(segment(0).style.animationPlayState).toBe('paused');
    });

    it('fails a picture that breaks, without reloading it', async () => {
      threeYears();
      await openFetchingAhead();
      fireEvent.click(button('Next'));
      await advance(0);

      fireEvent.error(picture());
      await advance(0);

      expect(within(story()).getByText(failure)).toBeVisible();
      expect(picture()).toBeNull();
    });
  });

  it("shows with a failed memory's message", async () => {
    withBlurhash();
    await openStory('/day/2026-11-11?year=2025');

    await advance(10_000);

    expect(within(story()).getByText(failure)).toBeVisible();
    expect(canvas()).not.toBeNull();
    expect(new Set(pixels(lastPainted()).map(String))).toEqual(new Set([String(plum)]));
  });

  it('does not show for a memory without a preview', async () => {
    withBlurhash({
      proxies: { thumbnail: null, preview: null, compactPreview: null, video: null },
    });
    renderApp('/day/2026-11-11?year=2025');

    const memory = await screen.findByRole('img', { name: 'Photo, 2025, 1 of 1' });
    expect(memory).toBeEmptyDOMElement();
  });

  it('leaves the player surface for a memory without one', async () => {
    await openStory('/day/2026-11-11?year=2025');
    expect(canvas()).toBeNull();

    await advance(10_000);

    expect(within(story()).getByText(failure)).toBeVisible();
    expect(canvas()).toBeNull();
  });
});
