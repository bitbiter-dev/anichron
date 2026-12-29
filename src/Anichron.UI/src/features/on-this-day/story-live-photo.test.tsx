import { fireEvent, screen, within, waitFor } from '@testing-library/react';
import { http } from 'msw';
import { act } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { problemResponse } from '../../test/handlers/auth';
import { memory, proxyPath, proxyUrl, yearGroup } from '../../test/handlers/flashbacks';
import { proxyAnswers } from '../../test/handlers/proxies';
import { freedSources, keptSource as fromMemoryOf } from '../../test/object-urls';
import { renderApp } from '../../test/render-app';
import { server } from '../../test/server';
import { advance, user } from '../../test/time';
import {
  ids,
  preview,
  storyName,
  flashback,
  story,
  button,
  showing,
  failure,
  middle,
  segment,
  circle,
  shown,
  openStory,
  serveThreeYears,
  previewsNotPrefetched,
  video,
  fire,
} from '../../test/story';

beforeEach(serveThreeYears);

describe('a Live Photo', () => {
  const movId = '0199a1b2-c3d4-7e5f-8a9b-0000000d2025';
  const keptSource = `memory:${proxyUrl(movId, 'video')}`;
  const live = (id: string, year: number) =>
    memory(id, year, {
      mediaType: 'LivePhoto',
      livePhotoVideoUrl: proxyPath(movId, 'video'),
    });

  beforeEach(() => {
    flashback.years = [yearGroup(2025, live(ids.a2025, 2025), memory(ids.b2025, 2025))];
  });

  it('shows its photo for 5 s and plays its video only when asked', async () => {
    const play = vi.spyOn(HTMLMediaElement.prototype, 'play');
    const { container } = await openStory('/day/2026-11-11?year=2025');
    await shown();

    await advance(4999);
    expect(play).not.toHaveBeenCalled();
    expect(video().hasAttribute('src')).toBe(false);
    expect(video()).not.toBeVisible();
    expect(showing()).toBe(preview(ids.a2025));
    expect(await axeResults(container)).toHaveNoViolations();
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('leaves the photo on screen when its video breaks, without reloading it', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await advance(1000);
    const src = vi.spyOn(HTMLMediaElement.prototype, 'src', 'set');
    await user().click(button('Play Live Photo'));
    await fire('playing');

    await fire('error');
    expect(video()).not.toBeVisible();
    expect(src).toHaveBeenCalledOnce();
    expect(showing()).toBe(preview(ids.a2025));
    await advance(3999);
    expect(showing()).toBe(preview(ids.a2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('plays nothing when its photo fails', async () => {
    const play = vi.spyOn(HTMLMediaElement.prototype, 'play');
    await openStory('/day/2026-11-11?year=2025');

    await advance(10_000);

    expect(within(story()).getByText(failure)).toBeVisible();
    expect(play).not.toHaveBeenCalled();
    expect(within(story()).queryByRole('button', { name: 'Play Live Photo' })).toBeNull();
  });

  it('stays muted after the sound was turned on for a video', async () => {
    flashback.years = [
      yearGroup(
        2025,
        memory(ids.c2025, 2025, {
          mediaType: 'Video',
          durationSeconds: 3,
          proxies: {
            thumbnail: null,
            preview: null,
            compactPreview: null,
            video: `proxies/${ids.c2025}/video?v=0`,
          },
        }),
        live(ids.a2025, 2025),
      ),
    ];
    renderApp('/day/2026-11-11?year=2025');
    await user().click(
      await within(await screen.findByRole('dialog')).findByRole('button', {
        name: 'Turn sound on',
      }),
    );
    expect(video().muted).toBe(false);

    await fire('ended');
    await shown();
    await user().click(button('Play Live Photo'));

    expect(video().getAttribute('src')).toBe(keptSource);
    expect(video().muted).toBe(true);
  });

  it('moves to the next memory from a tap in the middle', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();

    await user().click(middle());

    expect(showing()).toBe(preview(ids.b2025));
    expect(circle()).toBeNull();
  });

  it('pauses while held before its photo shows, playing nothing, and plays on when released', async () => {
    await openStory('/day/2026-11-11?year=2025');
    const pointer = user();
    await pointer.pointer({ keys: '[MouseLeft>]', target: middle() });
    await advance(1000);
    expect(video().hasAttribute('src')).toBe(false);
    const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

    await shown();
    await advance(30_000);
    expect(play).not.toHaveBeenCalled();
    expect(button('Play Live Photo')).toHaveAttribute('data-live', 'still');
    expect(showing()).toBe(preview(ids.a2025));

    await pointer.pointer({ keys: '[/MouseLeft]', target: middle() });
    expect(play).not.toHaveBeenCalled();
    await advance(4999);
    expect(showing()).toBe(preview(ids.a2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  describe('held', () => {
    async function hold() {
      const pointer = user();
      await pointer.pointer({ keys: '[MouseLeft>]', target: middle() });
      await advance(1000);
      return async () => {
        await pointer.pointer({ keys: '[/MouseLeft]', target: middle() });
      };
    }

    it('plays its video once more from the start, and the story holds still', async () => {
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      const play = vi.spyOn(HTMLMediaElement.prototype, 'play');
      const src = vi.spyOn(HTMLMediaElement.prototype, 'src', 'set');

      const release = await hold();
      expect(src).toHaveBeenCalledExactlyOnceWith(keptSource);
      expect(play).toHaveBeenCalledOnce();
      expect(video().muted).toBe(true);
      await fire('playing');
      expect(video()).toBeVisible();
      await advance(30_000);
      expect(showing()).toBe(preview(ids.a2025));
      await fire('ended');
      expect(video()).not.toBeVisible();
      expect(showing()).toBe(preview(ids.a2025));
      await release();

      expect(segment(0).style.animationPlayState).toBe('running');
    });

    it('leaves the video its button plays running, during the hold and after it', async () => {
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await user().click(button('Play Live Photo'));
      await fire('playing');
      const src = vi.spyOn(HTMLMediaElement.prototype, 'src', 'set');
      const pause = vi.spyOn(HTMLMediaElement.prototype, 'pause');

      const release = await hold();
      expect(button('Play Live Photo')).toHaveAttribute('data-live', 'playing');
      expect(video()).toBeVisible();
      await release();

      expect(video()).toBeVisible();
      expect(src).not.toHaveBeenCalled();
      expect(pause).not.toHaveBeenCalled();
      await fire('ended');
      const releaseAgain = await hold();
      expect(src).toHaveBeenCalledExactlyOnceWith(keptSource);
      await releaseAgain();
    });

    it('plays its video while the one its button asked for still loads, and brings the photo back', async () => {
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await user().click(button('Play Live Photo'));
      await user().click(button('Pause'));
      const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

      const release = await hold();
      expect(play).toHaveBeenCalledOnce();
      await fire('playing');
      expect(video()).toBeVisible();
      await release();

      expect(video()).not.toBeVisible();
    });

    it('leaves the video its button plays paused with the story', async () => {
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await user().click(button('Play Live Photo'));
      await fire('playing');
      await user().click(button('Pause'));
      const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

      const release = await hold();
      await release();

      expect(play).not.toHaveBeenCalled();
      expect(video()).toBeVisible();
    });

    it('stops its video when released, and the story plays on', async () => {
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      const release = await hold();
      await fire('playing');

      await release();

      expect(video()).not.toBeVisible();
      expect(video().hasAttribute('src')).toBe(false);
      expect(segment(0).style.animationPlayState).toBe('running');
      await advance(5000);
      expect(showing()).toBe(preview(ids.b2025));
    });

    it('plays its video while the story is paused', async () => {
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await user().click(button('Pause'));
      const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

      const release = await hold();

      expect(play).toHaveBeenCalledOnce();
      await release();
      expect(video().hasAttribute('src')).toBe(false);
      expect(within(story()).getByRole('button', { name: 'Play' })).toBeVisible();
    });

    it('keeps its Live pill showing what its video does, and hides the other controls', async () => {
      const live = () => button('Play Live Photo').getAttribute('data-live');
      await openStory('/day/2026-11-11?year=2025');
      await shown();

      const release = await hold();

      expect(button('Play Live Photo')).toBeVisible();
      expect(live()).toBe('loading');
      await fire('playing');
      expect(live()).toBe('playing');
      await fire('ended');
      expect(live()).toBe('still');
      expect(button('Play Live Photo')).toBeVisible();
      expect(within(story()).queryByRole('button', { name: 'Pause' })).toBeNull();
      expect(within(story()).queryByRole('button', { name: 'Star' })).toBeNull();
      expect(within(story()).getByText('1 year ago, today')).toBeVisible();
      await release();
    });

    it.each([
      ['photo', memory(ids.a2025, 2025)],
      [
        'video',
        memory(ids.a2025, 2025, {
          mediaType: 'Video',
          proxies: {
            thumbnail: null,
            preview: `proxies/${ids.a2025}/preview?v=1`,
            compactPreview: null,
            video: `proxies/${ids.a2025}/video?v=1`,
          },
        }),
      ],
      [
        'burst',
        memory(ids.a2025, 2025, {
          burst: { burstId: ids.c2025, isCover: true, count: 2 },
          livePhotoVideoUrl: proxyPath(movId, 'video'),
        }),
      ],
    ])('shows no Live pill on a hold on a %s', async (_, held) => {
      flashback.years = [yearGroup(2025, held)];
      renderApp('/day/2026-11-11?year=2025');
      await within(await screen.findByRole('dialog', { name: storyName })).findByRole('button', {
        name: 'Previous',
      });

      const release = await hold();

      expect(within(story()).queryByRole('button', { name: 'Play Live Photo' })).toBeNull();
      expect(within(story()).queryByRole('button', { name: 'Pause' })).toBeNull();
      await release();
    });

    it('plays its video when the story rests on it at the end', async () => {
      flashback.years = [yearGroup(2025, live(ids.a2025, 2025))];
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await advance(5000);
      const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

      const release = await hold();

      expect(video().getAttribute('src')).toBe(keptSource);
      expect(play).toHaveBeenCalledOnce();
      await release();
    });
  });

  it('shows no Live Photo button on a photo, nor before its photo shows', async () => {
    previewsNotPrefetched();
    flashback.years = [yearGroup(2025, memory(ids.b2025, 2025), live(ids.a2025, 2025))];
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    expect(within(story()).queryByRole('button', { name: 'Play Live Photo' })).toBeNull();

    await user().click(button('Next'));
    expect(within(story()).queryByRole('button', { name: 'Play Live Photo' })).toBeNull();
    await shown();

    expect(button('Play Live Photo')).toBeVisible();
  });

  describe('its Live Photo button', () => {
    async function replay() {
      await user().click(button('Play Live Photo'));
      for (let tries = 0; tries < 20 && !video().hasAttribute('src'); tries++) await advance(0);
      expect(video().hasAttribute('src')).toBe(true);
    }

    async function watched() {
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await advance(2000);
    }

    it('says Live, rings while its video loads, and pulses while it plays', async () => {
      const live = () => button('Play Live Photo').getAttribute('data-live');
      const { container } = await openStory('/day/2026-11-11?year=2025');
      await shown();

      expect(button('Play Live Photo')).toHaveTextContent('Live');
      expect(live()).toBe('still');
      await replay();
      expect(live()).toBe('loading');
      expect(await axeResults(container)).toHaveNoViolations();
      await fire('playing');
      expect(live()).toBe('playing');
      await fire('ended');
      expect(live()).toBe('still');
      await replay();
      expect(live()).toBe('loading');
      await fire('playing');
      expect(live()).toBe('playing');
      await fire('error');
      expect(live()).toBe('still');
    });

    it('stays still when its video reports playing after it ended', async () => {
      const live = () => button('Play Live Photo').getAttribute('data-live');
      await watched();
      await replay();
      await fire('playing');
      await fire('ended');

      await fire('playing');

      expect(live()).toBe('still');
      expect(video()).not.toBeVisible();
      await advance(2999);
      expect(showing()).toBe(preview(ids.a2025));
      await advance(1);
      expect(showing()).toBe(preview(ids.b2025));
    });

    it('stays still while the story is paused', async () => {
      const live = () => button('Play Live Photo').getAttribute('data-live');
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await replay();

      await user().click(button('Pause'));
      expect(live()).toBe('still');
      await user().click(button('Play'));
      expect(live()).toBe('loading');
      await fire('playing');
      await user().click(button('Pause'));
      expect(live()).toBe('still');
    });

    it('plays the video and holds the story still while it plays', async () => {
      const { container } = await openStory('/day/2026-11-11?year=2025');
      await shown();
      await advance(2000);
      const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

      await replay();
      expect(video().getAttribute('src')).toBe(keptSource);
      expect(video().muted).toBe(true);
      expect(play).toHaveBeenCalledOnce();
      await fire('playing');
      expect(video()).toBeVisible();
      expect(segment(0).style.animationPlayState).toBe('paused');
      await advance(30_000);
      expect(showing()).toBe(preview(ids.a2025));
      expect(await axeResults(container)).toHaveNoViolations();
      await fire('ended');

      expect(video()).not.toBeVisible();
      expect(segment(0).style.animationPlayState).toBe('running');
      await advance(2999);
      expect(showing()).toBe(preview(ids.a2025));
      await advance(1);
      expect(showing()).toBe(preview(ids.b2025));
    });

    it('keeps playing when a press ends anywhere else', async () => {
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      act(() => {
        button('Play Live Photo').focus();
      });
      await user().keyboard('{Enter}');
      expect(showing()).toBe(preview(ids.a2025));
      await fire('playing');

      fireEvent.pointerUp(window, { pointerId: 1 });
      await advance(0);

      expect(video()).toBeVisible();
      expect(video().hasAttribute('src')).toBe(true);
    });

    it('lets the story play on when the video breaks', async () => {
      await watched();
      await replay();
      await fire('playing');
      await advance(30_000);

      await fire('error');

      expect(video()).not.toBeVisible();
      expect(segment(0).style.animationPlayState).toBe('running');
      await advance(2999);
      expect(showing()).toBe(preview(ids.a2025));
      await advance(1);
      expect(showing()).toBe(preview(ids.b2025));
    });

    it('lets the story play on after its video stalled, and shows no circle', async () => {
      await watched();
      await replay();
      await fire('playing');

      await fire('waiting');
      await fire('ended');

      expect(segment(0).style.animationPlayState).toBe('running');
      expect(circle()).toBeNull();
      await advance(2999);
      expect(showing()).toBe(preview(ids.a2025));
      await advance(1);
      expect(showing()).toBe(preview(ids.b2025));
    });

    it('lets the story run until the video plays', async () => {
      await watched();
      await replay();

      expect(video()).not.toBeVisible();
      expect(segment(0).style.animationPlayState).toBe('running');
      await advance(3000);
      expect(showing()).toBe(preview(ids.b2025));
    });

    it('does nothing while its video plays, and plays it again once it ended', async () => {
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await advance(1000);
      const src = vi.spyOn(HTMLMediaElement.prototype, 'src', 'set');
      await replay();
      await fire('playing');

      await replay();
      expect(src).toHaveBeenCalledExactlyOnceWith(keptSource);
      expect(video()).toBeVisible();
      await advance(30_000);
      expect(showing()).toBe(preview(ids.a2025));
      await fire('ended');
      expect(video()).not.toBeVisible();

      await replay();
      expect(src.mock.calls).toEqual([[keptSource], [keptSource]]);
      await fire('playing');
      await fire('ended');
      await advance(3999);
      expect(showing()).toBe(preview(ids.a2025));
      await advance(1);
      expect(showing()).toBe(preview(ids.b2025));
    });

    it('plays its video on from where the story was paused', async () => {
      await watched();
      await replay();
      await fire('playing');
      await user().click(button('Pause'));
      const src = vi.spyOn(HTMLMediaElement.prototype, 'src', 'set');
      const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

      await replay();

      expect(play).toHaveBeenCalledOnce();
      expect(src).not.toHaveBeenCalled();
      expect(video()).toBeVisible();
      expect(button('Pause')).toBeVisible();
    });

    it('plays the story on when it was paused', async () => {
      await watched();
      await user().click(button('Pause'));
      await advance(30_000);
      const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

      await replay();

      expect(play).toHaveBeenCalledOnce();
      expect(button('Pause')).toBeVisible();
      await fire('playing');
      await fire('ended');
      await advance(3000);
      expect(showing()).toBe(preview(ids.b2025));
      expect(button('Pause')).toBeVisible();
    });

    it('plays the video when the story rests on it at its end', async () => {
      flashback.years = [yearGroup(2025, live(ids.a2025, 2025))];
      await watched();
      await advance(10_000);
      const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

      await replay();
      expect(play).toHaveBeenCalledOnce();
      await fire('playing');
      expect(video()).toBeVisible();
      await fire('ended');

      await advance(60_000);
      expect(showing()).toBe(preview(ids.a2025));
      expect(segment(0)).toHaveStyle({ animationPlayState: 'paused' });
    });

    it('loads its video when the story came to it from a video', async () => {
      flashback.years = [
        yearGroup(
          2025,
          memory(ids.b2025, 2025, {
            mediaType: 'Video',
            durationSeconds: 12,
            proxies: {
              thumbnail: proxyPath(ids.b2025, 'thumbnail'),
              preview: proxyPath(ids.b2025, 'preview'),
              compactPreview: null,
              video: proxyPath(ids.b2025, 'video'),
            },
          }),
          live(ids.a2025, 2025),
        ),
      ];
      renderApp('/day/2026-11-11?year=2025');
      await screen.findByRole('dialog', { name: storyName });
      await waitFor(() => {
        expect(video().getAttribute('src')).toBe(proxyUrl(ids.b2025, 'video'));
      });
      await fire('ended');
      await shown();

      await replay();

      expect(video().getAttribute('src')).toBe(keptSource);
    });

    it('lets the next memory run on its own clock when the story moves on during a replay', async () => {
      previewsNotPrefetched();
      flashback.years.push(yearGroup(2023, memory(ids.a2023, 2023)));
      await watched();
      await replay();
      await fire('playing');

      await user().click(button('Next'));
      await shown();

      expect(video().hasAttribute('src')).toBe(false);
      await advance(4999);
      expect(showing()).toBe(preview(ids.b2025));
      await advance(1);
      expect(await shown()).not.toBe(preview(ids.b2025));
    });
  });

  describe('its video, kept loaded', () => {
    const movOf = (id: string) => id.replace('0000000', '0000mov');
    const motionOf = (id: string) => proxyUrl(movOf(id), 'video');
    const liveAt = (id: string, year: number) =>
      memory(id, year, {
        mediaType: 'LivePhoto',
        livePhotoVideoUrl: proxyPath(movOf(id), 'video'),
      });
    let received: string[];
    let answer: (url: string) => Promise<Response | undefined> | undefined;
    const fetched = () => received.filter((url) => url.includes('mov'));

    beforeEach(() => {
      received = [];
      answer = () => undefined;
      server.use(proxyAnswers(received, (url) => answer(url)));
    });

    async function fetchedVideos(...urls: string[]) {
      await waitFor(() => {
        expect(fetched()).toEqual(urls);
      });
    }

    it('plays from memory when the story comes back to it', async () => {
      flashback.years = [yearGroup(2025, liveAt(ids.a2025, 2025), memory(ids.b2025, 2025))];
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await fetchedVideos(motionOf(ids.a2025));

      fireEvent.click(button('Next'));
      await shown();
      fireEvent.click(button('Previous'));
      await shown();
      fireEvent.click(button('Play Live Photo'));

      expect(video().getAttribute('src')).toBe(fromMemoryOf(motionOf(ids.a2025)));
      expect(fetched()).toEqual([motionOf(ids.a2025)]);
    });

    it('downloads no video before the previews of the memory showing and the next two', async () => {
      let arrive: () => void = () => undefined;
      answer = (url) =>
        url === preview(ids.b2025)
          ? new Promise((resolve) => {
              arrive = () => {
                resolve(undefined);
              };
            })
          : undefined;
      flashback.years = [yearGroup(2025, liveAt(ids.a2025, 2025), liveAt(ids.b2025, 2025))];
      await openStory('/day/2026-11-11?year=2025');
      await advance(1000);
      expect(fetched()).toEqual([]);

      arrive();

      await fetchedVideos(motionOf(ids.a2025), motionOf(ids.b2025));
      expect(received.indexOf(motionOf(ids.a2025))).toBeGreaterThan(
        received.indexOf(preview(ids.b2025)),
      );
    });

    it('downloads the videos of the Live Photo showing and the next one, and plays them from memory', async () => {
      flashback.years = [
        yearGroup(2025, memory(ids.a2025, 2025), liveAt(ids.b2025, 2025)),
        yearGroup(2023, liveAt(ids.a2023, 2023), liveAt(ids.a2021, 2023)),
      ];
      await openStory('/day/2026-11-11?year=2025');
      await fetchedVideos(motionOf(ids.b2025));

      fireEvent.click(button('Next'));
      await shown();
      await fetchedVideos(motionOf(ids.b2025), motionOf(ids.a2023));
      fireEvent.click(button('Play Live Photo'));

      expect(video().getAttribute('src')).toBe(fromMemoryOf(motionOf(ids.b2025)));
    });

    it('downloads no video of a burst', async () => {
      flashback.years = [
        yearGroup(
          2025,
          memory(ids.a2025, 2025, {
            mediaType: 'LivePhoto',
            livePhotoVideoUrl: proxyPath(movOf(ids.a2025), 'video'),
            burst: { burstId: ids.c2025, isCover: true, count: 2 },
          }),
          liveAt(ids.b2025, 2025),
        ),
      ];
      await openStory('/day/2026-11-11?year=2025');

      await fetchedVideos(motionOf(ids.b2025));
      expect(fetched()).toEqual([motionOf(ids.b2025)]);
    });

    it('downloads the next Live Photo video past a photo', async () => {
      flashback.years = [
        yearGroup(2025, memory(ids.a2025, 2025), memory(ids.b2025, 2025)),
        yearGroup(2023, liveAt(ids.a2023, 2023)),
      ];
      await openStory('/day/2026-11-11?year=2025');

      await fetchedVideos(motionOf(ids.a2023));
    });

    it('keeps every video it downloaded, even once the story closes', async () => {
      const order = [ids.a2025, ids.b2025, ids.c2025, ids.a2023];
      flashback.years = [yearGroup(2025, ...order.map((id) => liveAt(id, 2025)))];
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      for (let step = 0; step < 3; step++) {
        fireEvent.click(button('Next'));
        await shown();
      }
      for (let step = 0; step < 3; step++) {
        fireEvent.click(button('Previous'));
        await shown();
      }
      await fetchedVideos(...order.map(motionOf));

      fireEvent.click(button('Close'));
      await advance(0);

      expect(freedSources()).toEqual([]);
    });

    it('aborts a video download the story moved past', async () => {
      const aborted: string[] = [];
      server.use(
        http.get('/api/v1/proxies/:id/video', ({ request }) => {
          received.push(new URL(request.url).pathname + new URL(request.url).search);
          request.signal.addEventListener('abort', () => {
            aborted.push(request.url);
          });
          return new Promise<Response>(() => undefined);
        }),
      );
      flashback.years = [
        yearGroup(2025, liveAt(ids.a2025, 2025), memory(ids.b2025, 2025), memory(ids.c2025, 2025)),
      ];
      await openStory('/day/2026-11-11?year=2025');
      await fetchedVideos(motionOf(ids.a2025));

      fireEvent.click(button('Next'));
      await advance(0);

      expect(aborted).toHaveLength(1);
    });

    it('plays a video asked for before it arrived from memory, without a second download', async () => {
      let arrive: () => void = () => undefined;
      answer = (url) =>
        url.includes('mov')
          ? new Promise((resolve) => {
              arrive = () => {
                resolve(undefined);
              };
            })
          : undefined;
      flashback.years = [yearGroup(2025, liveAt(ids.a2025, 2025), memory(ids.b2025, 2025))];
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await fetchedVideos(motionOf(ids.a2025));

      fireEvent.click(button('Play Live Photo'));
      await advance(0);
      expect(video().hasAttribute('src')).toBe(false);
      arrive();

      await waitFor(() => {
        expect(video().getAttribute('src')).toBe(fromMemoryOf(motionOf(ids.a2025)));
      });
      expect(fetched()).toEqual([motionOf(ids.a2025)]);
    });

    it('downloads a video asked for ahead of the previews still to come', async () => {
      let arrive: () => void = () => undefined;
      answer = (url) =>
        url === preview(ids.b2025)
          ? new Promise((resolve) => {
              arrive = () => {
                resolve(undefined);
              };
            })
          : undefined;
      flashback.years = [yearGroup(2025, liveAt(ids.a2025, 2025), memory(ids.b2025, 2025))];
      await openStory('/day/2026-11-11?year=2025');
      await shown();

      fireEvent.click(button('Play Live Photo'));

      await fetchedVideos(motionOf(ids.a2025));
      arrive();
      await waitFor(() => {
        expect(received.filter((url) => url === preview(ids.b2025))).toHaveLength(2);
      });
    });

    it('plays from the network a video the server refuses', async () => {
      answer = (url) =>
        Promise.resolve(url.includes('mov') ? problemResponse(404, 'not_found') : undefined);
      flashback.years = [yearGroup(2025, liveAt(ids.a2025, 2025), memory(ids.b2025, 2025))];
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      await fetchedVideos(motionOf(ids.a2025));
      await advance(0);

      fireEvent.click(button('Play Live Photo'));

      expect(video().getAttribute('src')).toBe(motionOf(ids.a2025));
      expect(fetched()).toHaveLength(1);
    });
  });
});
