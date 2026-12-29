import { fireEvent, screen, within, waitFor } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { interactionAnswers } from '../../test/handlers/assets';
import { refreshSucceeds } from '../../test/handlers/auth';
import { memory, proxyPath, yearGroup } from '../../test/handlers/flashbacks';
import { proxyAnswers } from '../../test/handlers/proxies';
import { keptSource as fromMemoryOf } from '../../test/object-urls';
import { reduceMotion } from '../../test/reduced-motion';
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
  picture,
  shown,
  serveThreeYears,
  previewsNotPrefetched,
  clip,
  video,
  film,
  fire,
} from '../../test/story';

beforeEach(serveThreeYears);

describe('a video', () => {
  async function openVideo(path = '/day/2026-11-11?year=2025') {
    const rendered = renderApp(path);
    await screen.findByRole('dialog', { name: storyName });
    await waitFor(() => {
      expect(story().querySelector('video')).not.toBeNull();
    });
    return rendered;
  }

  beforeEach(() => {
    flashback.years = [
      yearGroup(2025, film(ids.a2025, 2025), memory(ids.b2025, 2025), film(ids.c2025, 2025)),
      yearGroup(2023, memory(ids.a2023, 2023)),
    ];
  });

  it('plays in the story, muted and inline, until it ends', async () => {
    const play = vi.spyOn(HTMLMediaElement.prototype, 'play');
    const { container } = await openVideo();

    expect(video().getAttribute('src')).toBe(clip(ids.a2025));
    expect(video().muted).toBe(true);
    expect(video().playsInline).toBe(true);
    expect(play).toHaveBeenCalled();
    await fire('playing');
    await advance(30_000);
    expect(video()).toBeVisible();
    await fire('ended');

    expect(showing()).toBe(preview(ids.b2025));
    expect(video()).not.toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('shows no native controls in a browser that turns them on for every new video', async () => {
    const create = document.createElement.bind(document);
    vi.spyOn(document, 'createElement').mockImplementation(
      (tag: string, options?: ElementCreationOptions) => {
        const element = create(tag, options);
        if (element instanceof HTMLVideoElement) element.controls = true;
        return element;
      },
    );
    await openVideo();

    expect(video().controls).toBe(false);
  });

  it('rests on its end when it is the last memory', async () => {
    flashback.years = [yearGroup(2025, film(ids.a2025, 2025))];
    await openVideo();
    await fire('playing');

    const play = vi.spyOn(HTMLMediaElement.prototype, 'play');
    await fire('ended');
    await advance(60_000);
    const pointer = user();
    await pointer.pointer({ keys: '[MouseLeft>]', target: middle() });
    await advance(1000);
    await pointer.pointer({ keys: '[/MouseLeft]', target: middle() });
    await user().click(button('Pause'));
    await user().click(button('Play'));

    expect(play).not.toHaveBeenCalled();
    expect(video()).toBeVisible();
    expect(segment(0)).toHaveStyle({ animationPlayState: 'paused' });
  });

  it('loads its video once while it plays', async () => {
    await openVideo();
    const src = vi.spyOn(HTMLMediaElement.prototype, 'src', 'set');

    await fire('playing');
    await advance(5000);

    expect(src).not.toHaveBeenCalled();
  });

  it('shows its preview from memory as its poster, once downloaded', async () => {
    await openVideo();

    await waitFor(() => {
      expect(video().getAttribute('poster')).toBe(fromMemoryOf(preview(ids.a2025)));
    });
  });

  it('stops waiting for it 10 s after it started, however much of its poster arrives', async () => {
    let stream: ReadableStreamDefaultController<Uint8Array> | undefined;
    server.use(
      http.get('/api/v1/proxies/:id/:type', ({ request }) => {
        const { pathname, search } = new URL(request.url);
        if (pathname + search !== preview(ids.a2025)) return undefined;
        return new HttpResponse(
          new ReadableStream<Uint8Array>({
            start(controller) {
              stream = controller;
            },
          }),
        );
      }),
    );
    await openVideo();

    await advance(9000);
    stream?.enqueue(new Uint8Array([1]));
    await advance(1000);

    expect(video()).not.toBeVisible();
    expect(segment(0).style.animationDuration).toBe('5000ms');
  });

  it('plays when its poster cannot be downloaded', async () => {
    server.use(
      proxyAnswers([], (url) =>
        url === preview(ids.a2025) ? new HttpResponse(null, { status: 404 }) : undefined,
      ),
    );
    await openVideo();
    await advance(1000);

    await fire('playing');

    expect(video()).toBeVisible();
    expect(video().getAttribute('poster')).toBe('');
    expect(within(story()).queryByText(failure)).toBeNull();
  });

  it('has no poster without a preview', async () => {
    flashback.years = [
      yearGroup(
        2025,
        film(ids.a2025, 2025, {
          proxies: {
            thumbnail: null,
            preview: null,
            compactPreview: null,
            video: proxyPath(ids.a2025, 'video'),
          },
        }),
      ),
    ];
    await openVideo();

    expect(video().getAttribute('poster')).toBe('');
  });

  it('lasts at most 120 s from the moment it plays', async () => {
    await openVideo();
    await advance(9000);
    await fire('playing');

    await advance(119_999);
    expect(video()).toBeVisible();
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('keeps its clock when it plays again after a pause', async () => {
    await openVideo();
    await fire('playing');
    await advance(20_000);
    await user().click(button('Pause'));
    await user().click(button('Play'));
    await fire('playing');

    await advance(99_999);
    expect(video()).toBeVisible();
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('pauses with the story and plays on when it plays', async () => {
    await openVideo();
    await fire('playing');
    const pause = vi.spyOn(HTMLMediaElement.prototype, 'pause');
    const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

    await user().click(button('Pause'));
    expect(pause).toHaveBeenCalled();
    await advance(120_000);
    expect(play).not.toHaveBeenCalled();
    expect(video()).toBeVisible();

    await user().click(button('Play'));
    expect(play).toHaveBeenCalled();
  });

  it('tries to play again on the next change when the browser refused to play it', async () => {
    const play = vi
      .spyOn(HTMLMediaElement.prototype, 'play')
      .mockRejectedValue(new DOMException('Low Power Mode', 'NotAllowedError'));
    await openVideo();
    await advance(0);
    play.mockClear();

    await user().keyboard('m');

    expect(play).toHaveBeenCalled();
  });

  it('pauses while held', async () => {
    await openVideo();
    await fire('playing');
    const pause = vi.spyOn(HTMLMediaElement.prototype, 'pause');
    const play = vi.spyOn(HTMLMediaElement.prototype, 'play');
    const pointer = user();

    await pointer.pointer({ keys: '[MouseLeft>]', target: button('Next') });
    await advance(120_000);
    expect(pause).toHaveBeenCalled();
    expect(video()).toBeVisible();
    expect(play).not.toHaveBeenCalled();

    await pointer.pointer({ keys: '[/MouseLeft]', target: button('Next') });
    expect(play).toHaveBeenCalled();
  });

  it('holds its progress segment still until it plays, then fills it over its length', async () => {
    await openVideo();
    expect(segment(0).style.animationPlayState).toBe('paused');

    await fire('playing');

    expect(segment(0).style.animationPlayState).toBe('running');
    expect(segment(0).style.animationDuration).toBe('12000ms');
  });

  it.each([
    [90, '90000ms'],
    [150, '120000ms'],
    [null, '120000ms'],
  ])(
    'fills the progress segment of a video of %s s over at most 120 s',
    async (durationSeconds, filling) => {
      flashback.years = [yearGroup(2025, film(ids.a2025, 2025, { durationSeconds }))];
      await openVideo();
      await fire('playing');

      expect(segment(0).style.animationDuration).toBe(filling);
    },
  );

  it('fills the progress segment of a photo over 5 s', async () => {
    await openVideo();
    await fire('ended');

    expect(segment(1).style.animationDuration).toBe('5000ms');
  });

  it('shows its poster for 5 s when it breaks again after its reload, then moves on', async () => {
    await openVideo();
    const play = vi.spyOn(HTMLMediaElement.prototype, 'play');
    const first = video();

    await fire('error');
    expect(video()).toBe(first);
    expect(play).toHaveBeenCalled();
    expect(picture()).toBeNull();
    await fire('error');

    expect(video()).not.toBeVisible();
    expect(video().hasAttribute('src')).toBe(false);
    expect(showing()).toBe(preview(ids.a2025));
    expect(within(story()).queryByText(failure)).toBeNull();
    expect(segment(0).style.animationDuration).toBe('5000ms');
    await advance(4999);
    expect(showing()).toBe(preview(ids.a2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('shows its poster for 5 s when it breaks while playing and again after its reload', async () => {
    await openVideo();
    await fire('playing');

    await fire('error');
    await fire('error');

    expect(video()).not.toBeVisible();
    expect(showing()).toBe(preview(ids.a2025));
    expect(segment(0).style.animationDuration).toBe('5000ms');
    await advance(4999);
    expect(showing()).toBe(preview(ids.a2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('plays after its reload', async () => {
    await openVideo();

    await fire('error');
    await fire('playing');
    await advance(119_999);

    expect(video()).toBeVisible();
  });

  it('reloads the same video once, and plays it', async () => {
    await openVideo();
    await advance(1000);
    const src = vi.spyOn(HTMLMediaElement.prototype, 'src', 'set');
    const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

    await fire('error');

    expect(src.mock.calls).toEqual([[clip(ids.a2025)]]);
    expect(play).toHaveBeenCalledOnce();
  });

  it('reloads and plays a later video, after the session renewed for an earlier one', async () => {
    await openVideo();
    await fire('error');
    await fire('playing');
    await fire('ended');
    await advance(5000);
    expect(video().getAttribute('src')).toBe(clip(ids.c2025));
    const src = vi.spyOn(HTMLMediaElement.prototype, 'src', 'set');
    const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

    await fire('error');

    expect(src.mock.calls).toEqual([[clip(ids.c2025)]]);
    expect(play).toHaveBeenCalledOnce();
  });

  it('shows its poster when it has not played after 10 s', async () => {
    await openVideo();
    await user().click(button('Previous'));

    await advance(9999);
    expect(picture()).toBeNull();
    await advance(1);

    expect(video()).not.toBeVisible();
    expect(showing()).toBe(preview(ids.a2025));
  });

  it('ignores a video that ends or breaks after the story moved on', async () => {
    previewsNotPrefetched();
    await openVideo();
    const src = vi.spyOn(HTMLMediaElement.prototype, 'src', 'set');
    await fire('error');
    await user().click(button('Next'));
    await shown();

    await fire('ended');
    await fire('error');
    await fire('playing');

    expect(showing()).toBe(preview(ids.b2025));
    expect(src).toHaveBeenCalledTimes(1);
    await advance(4999);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('does not reload a video the story moved on from while its session renewed', async () => {
    await openVideo();
    fireEvent.error(video());
    const src = vi.spyOn(HTMLMediaElement.prototype, 'src', 'set');
    fireEvent.click(button('Next'));
    await advance(0);

    expect(src).not.toHaveBeenCalled();
  });

  it('plays every video in one element, and lets go of the one it left', async () => {
    await openVideo();
    const shared = video();
    const pause = vi.spyOn(HTMLMediaElement.prototype, 'pause');
    const load = vi.spyOn(HTMLMediaElement.prototype, 'load');
    await fire('playing');

    await fire('ended');
    expect(pause).toHaveBeenCalled();
    expect(load).toHaveBeenCalledOnce();
    expect(video().hasAttribute('src')).toBe(false);
    await shown();
    await user().click(button('Pause'));
    await user().click(button('Play'));
    expect(load).toHaveBeenCalledOnce();
    await advance(5000);

    expect(video()).toBe(shared);
    expect(video()).toBeVisible();
    expect(video().getAttribute('src')).toBe(clip(ids.c2025));
    expect(load).toHaveBeenCalledOnce();
  });

  it('waits for a video to play again when returning to it', async () => {
    await openVideo();
    await fire('playing');
    await advance(1000);
    const src = vi.spyOn(HTMLMediaElement.prototype, 'src', 'set');

    await user().click(button('Previous'));
    expect(src).toHaveBeenCalledWith(clip(ids.a2025));
    expect(segment(0).style.animationPlayState).toBe('paused');
    await advance(9999);
    expect(video()).toBeVisible();
    await advance(1);
    expect(video()).not.toBeVisible();
  });

  it('pauses its video while Hide plays', async () => {
    server.use(refreshSucceeds(), interactionAnswers([]));
    await openVideo();
    await fire('playing');
    const pause = vi.spyOn(HTMLMediaElement.prototype, 'pause');

    fireEvent.click(button('Hide'));
    await advance(0);

    expect(pause).toHaveBeenCalled();
    expect(video()).toBeVisible();
  });

  it('pauses its video while the story is held', async () => {
    await openVideo();
    await fire('playing');
    const pause = vi.spyOn(HTMLMediaElement.prototype, 'pause');
    const pointer = user();

    await pointer.pointer({ keys: '[MouseLeft>]', target: button('Next') });
    await advance(1000);

    expect(pause).toHaveBeenCalled();
    await pointer.pointer({ keys: '[/MouseLeft]', target: button('Next') });
  });

  it('stops its progress while it stalls, for as long as it stalls, and fills on once it plays', async () => {
    await openVideo();
    await fire('playing');
    await advance(2000);

    await fire('waiting');
    expect(segment(0).style.animationPlayState).toBe('paused');
    await advance(600_000);
    expect(video()).toBeVisible();
    expect(within(story()).queryByText(failure)).toBeNull();
    await fire('playing');

    expect(segment(0).style.animationPlayState).toBe('running');
    expect(segment(0).style.animationDuration).toBe('12000ms');
  });

  it('counts only the time it played towards its 120 s', async () => {
    flashback.years = [
      yearGroup(2025, film(ids.a2025, 2025, { durationSeconds: null }), memory(ids.b2025, 2025)),
    ];
    await openVideo();
    await fire('playing');
    await advance(20_000);
    await fire('waiting');
    await advance(300_000);
    await fire('playing');

    await advance(99_999);
    expect(video()).toBeVisible();
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('keeps its 10 s to start playing through a stall reported while it loads', async () => {
    await openVideo();

    await fire('waiting');
    await advance(10_000);

    expect(video()).not.toBeVisible();
    expect(showing()).toBe(preview(ids.a2025));
  });

  it('starts filling on its first play after a stall reported while it loads', async () => {
    await openVideo();

    await fire('waiting');
    await fire('playing');

    expect(segment(0).style.animationPlayState).toBe('running');
  });

  it('ignores a stall reported once the story moved on from it', async () => {
    previewsNotPrefetched();
    await openVideo();
    await fire('playing');
    await fire('ended');
    await shown();

    await fire('waiting');

    expect(segment(1).style.animationPlayState).toBe('running');
    await advance(5000);
    expect(video().getAttribute('src')).toBe(clip(ids.c2025));
  });

  describe('its circle', () => {
    const circleOf = () => circle()?.getAttribute('data-circle');

    async function gone() {
      await advance(1000);
      expect(circle()).toBeNull();
    }

    it('shows a pause circle with its ring while it loads, and none once it plays', async () => {
      const { container } = await openVideo();

      expect(circleOf()).toBe('loading');
      expect(circle()?.querySelector('.live-ring')).not.toBeNull();
      expect(await axeResults(container)).toHaveNoViolations();
      await fire('playing');

      await gone();
    });

    it('cuts the circle away under reduced motion', async () => {
      reduceMotion();
      await openVideo();
      await fire('playing');

      await advance(32);
      expect(circle()).toBeNull();
    });

    it('cuts its play flash away under reduced motion', async () => {
      reduceMotion();
      await openVideo();
      await fire('playing');
      await advance(32);
      await user().click(middle());
      await user().click(middle());
      expect(circleOf()).toBe('resumed');

      await advance(250 + 32);
      expect(circle()).toBeNull();
    });

    it('flashes no play when the story opens on it and it first plays', async () => {
      await openVideo();

      fireEvent.playing(video());

      expect(circleOf()).not.toBe('resumed');
      await gone();
    });

    it('shows the loading circle while it stalls, and none once it plays on', async () => {
      await openVideo();
      await fire('playing');
      await gone();

      await fire('waiting');
      expect(circleOf()).toBe('loading');
      await fire('playing');

      await gone();
    });

    it('pauses the story from a tap in the middle, and plays it on from another, flashing play', async () => {
      const { container } = await openVideo();
      await fire('playing');
      await advance(2000);
      const pause = vi.spyOn(HTMLMediaElement.prototype, 'pause');
      const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

      await user().click(middle());
      expect(circleOf()).toBe('paused');
      expect(button('Play')).toBeVisible();
      expect(segment(0).style.animationPlayState).toBe('paused');
      expect(pause).toHaveBeenCalled();
      expect(video().muted).toBe(true);
      expect(await axeResults(container)).toHaveNoViolations();

      await user().click(middle());
      expect(circleOf()).toBe('resumed');
      expect(button('Pause')).toBeVisible();
      expect(segment(0).style.animationPlayState).toBe('running');
      expect(play).toHaveBeenCalled();
      expect(video()).toBeVisible();
    });

    it('keeps its play flash for 0.25 s of the story running, then fades it', async () => {
      await openVideo();
      await fire('playing');
      await user().click(middle());
      await user().click(middle());
      await advance(150);
      await fire('waiting');
      await advance(60_000);
      expect(circleOf()).toBe('loading');
      await fire('playing');

      await advance(99);
      expect(circleOf()).toBe('resumed');
      await advance(1);
      await gone();
    });

    it('pauses and plays on alike from the top button, Space and Enter', async () => {
      await openVideo();
      await fire('playing');

      await user().click(button('Pause'));
      expect(circleOf()).toBe('paused');
      await user().keyboard(' ');
      expect(circleOf()).toBe('resumed');
      expect(button('Pause')).toBeVisible();
      await user().click(story());
      await user().keyboard('{Enter}');
      expect(circleOf()).toBe('paused');
      expect(button('Play')).toBeVisible();
    });

    it('pauses when starred, showing its pause circle, and plays on from a tap in the middle', async () => {
      server.use(interactionAnswers([]));
      await openVideo();
      await fire('playing');
      const pause = vi.spyOn(HTMLMediaElement.prototype, 'pause');
      const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

      await user().click(button('Star'));
      expect(circleOf()).toBe('paused');
      expect(pause).toHaveBeenCalled();
      expect(play).not.toHaveBeenCalled();

      await user().click(middle());
      expect(circleOf()).toBe('resumed');
      expect(button('Pause')).toBeVisible();
      expect(play).toHaveBeenCalled();
    });

    it('toggles once on Enter on the focused pause button', async () => {
      await openVideo();
      await fire('playing');

      await user().keyboard('{Enter}');

      expect(circleOf()).toBe('paused');
      expect(button('Play')).toBeVisible();
    });

    it('keeps its ring when paused while it loads, until it can play', async () => {
      await openVideo();

      await user().click(middle());
      expect(circleOf()).toBe('loading');
      expect(button('Play')).toBeVisible();
      await fire('canPlay');

      expect(circleOf()).toBe('paused');
    });

    it('keeps its ring once it can play until it plays', async () => {
      await openVideo();

      await fire('canPlay');

      expect(circleOf()).toBe('loading');
    });

    it('flashes play from its first play when played on while it loads', async () => {
      await openVideo();
      await user().click(middle());
      await user().click(middle());
      await advance(1000);
      expect(circleOf()).toBe('loading');

      await fire('playing');
      await advance(249);
      expect(circleOf()).toBe('resumed');
      await advance(1);
      await gone();
    });

    it('flashes play no more once the story moves on', async () => {
      await openVideo();
      await fire('playing');
      await user().click(middle());
      await user().click(middle());

      await user().click(button('Previous'));
      await fire('playing');

      expect(circleOf()).toBe('loading');
      await gone();
    });

    it('hides while the story is held', async () => {
      await openVideo();
      await fire('playing');
      await user().click(middle());
      const pointer = user();

      await pointer.pointer({ keys: '[MouseLeft>]', target: button('Next') });
      await advance(1000);

      expect(circle()).not.toBeVisible();
      await pointer.pointer({ keys: '[/MouseLeft]', target: button('Next') });
      expect(circle()).toBeVisible();
    });

    it('shows none once the last video ended and the story rests on it', async () => {
      flashback.years = [yearGroup(2025, film(ids.a2025, 2025))];
      await openVideo();
      await fire('playing');
      await fire('ended');

      await user().click(middle());

      expect(button('Play')).toBeVisible();
      await gone();
    });

    it('shows none on the poster of a video that failed while paused', async () => {
      await openVideo();
      await user().click(middle());

      await fire('error');
      await fire('error');

      expect(showing()).toBe(preview(ids.a2025));
      await gone();
    });

    it('shows none on a photo, which pauses from the top button', async () => {
      await openVideo();
      await fire('ended');
      await shown();

      await user().click(button('Pause'));

      await gone();
    });
  });

  describe('its sound', () => {
    const sound = (name: string | RegExp) => within(story()).getByRole('button', { name });

    const icons = () =>
      [...sound(/^Turn sound/).querySelectorAll('svg')].map((icon) =>
        icon
          .getAttribute('class')
          ?.split(' ')
          .find((name) => name.startsWith('lucide-')),
      );

    it('is a round glass button as tall as the pill, on the pill line', async () => {
      await openVideo();

      expect(sound('Turn sound on')).toHaveClass(
        'size-(--pill-height)',
        'bottom-(--player-pill-bottom)',
        'player-glass',
        'text-on-player',
        'rounded-full',
      );
      expect(sound('Turn sound on')).not.toHaveClass('size-11');
      expect(icons()).toEqual(['lucide-volume-x']);
    });

    it('crossfades its icon when pressed', async () => {
      await openVideo();

      await user().click(sound('Turn sound on'));

      expect(icons()).toEqual(['lucide-volume-x', 'lucide-volume-2']);
      await advance(1000);
      expect(icons()).toEqual(['lucide-volume-2']);
    });

    it('swaps its icon at once under reduced motion', async () => {
      reduceMotion();
      await openVideo();

      await user().click(sound('Turn sound on'));
      await advance(0);

      expect(icons()).toEqual(['lucide-volume-2']);
    });

    it('keeps its button in the corner, also before the first video plays', async () => {
      await openVideo();

      expect(sound('Turn sound on')).toHaveClass('right-2');
      await fire('playing');
      await advance(5000);
      expect(sound('Turn sound on')).toHaveClass('right-2');
    });

    it('is off at first, and the speaker button turns it on and off', async () => {
      const { container } = await openVideo();
      await advance(2000);

      await user().click(sound('Turn sound on'));
      expect(video().muted).toBe(false);
      expect(await axeResults(container)).toHaveNoViolations();
      await user().click(sound('Turn sound off'));
      expect(video().muted).toBe(true);
      expect(video()).toBeVisible();
    });

    it('stays on for the next video', async () => {
      await openVideo();
      await fire('playing');
      await advance(1000);
      await user().click(sound('Turn sound on'));
      await fire('ended');
      await shown();
      await advance(5000);

      expect(video().getAttribute('src')).toBe(clip(ids.c2025));
      expect(video().muted).toBe(false);
      expect(sound('Turn sound off')).toBeVisible();
    });

    it('turns on and off with M', async () => {
      await openVideo();

      await user().keyboard('m');
      expect(video().muted).toBe(false);
      await user().keyboard('m');
      expect(video().muted).toBe(true);
    });

    it('turns on and off with M under Caps Lock or Shift', async () => {
      await openVideo();

      await user().keyboard('M');
      expect(video().muted).toBe(false);
      await user().keyboard('{Shift>}M{/Shift}');
      expect(video().muted).toBe(true);
    });

    it('stays as it is on a photo, where M does nothing and the middle third moves on', async () => {
      await openVideo();
      await fire('ended');
      await shown();

      await user().keyboard('m');
      expect(within(story()).queryByRole('button', { name: /^Turn sound/ })).toBeNull();
      await user().click(middle());

      expect(video().getAttribute('src')).toBe(clip(ids.c2025));
      expect(video().muted).toBe(true);
    });

    it('hides its button while the story is held', async () => {
      await openVideo();
      await fire('playing');
      await advance(1000);
      const pointer = user();

      await pointer.pointer({ keys: '[MouseLeft>]', target: button('Next') });
      await advance(500);

      expect(within(story()).queryByRole('button', { name: 'Turn sound on' })).toBeNull();
    });
  });
});
