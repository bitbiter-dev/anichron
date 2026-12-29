import { screen, within } from '@testing-library/react';
import { act } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { interactionAnswers } from '../../test/handlers/assets';
import { miraSession, refreshSucceeds } from '../../test/handlers/auth';
import { memory, proxyPath, proxyUrl, yearGroup } from '../../test/handlers/flashbacks';
import { sessionWith } from '../../test/handlers/profile';
import { reduceMotion } from '../../test/reduced-motion';
import { server } from '../../test/server';
import { advance, user } from '../../test/time';
import {
  ids,
  preview,
  flashback,
  story,
  button,
  fromMemory,
  showing,
  drag,
  swipe,
  pushLands,
  track,
  onScreen,
  shown,
  openStory,
  serveThreeYears,
} from '../../test/story';

beforeEach(serveThreeYears);

describe('the year change', () => {
  const leaving = () => story().querySelector('[inert][data-direction]');
  const rail = () => leaving()?.parentElement as HTMLElement;
  const leavingPicture = () => leaving()?.querySelector('img')?.getAttribute('src') ?? null;
  const leavingSegments = () =>
    [...(leaving()?.querySelectorAll('ol > li > span') ?? [])].map((span) =>
      span.getAttribute('data-state'),
    );
  const liveSegment = () => onScreen('ol > li > span') as HTMLElement;
  const bottomBars = () => [...story().querySelectorAll<HTMLElement>('[data-floating]')];

  function shoveCurve() {
    const share = 0.1;
    const hardness = 1.3;
    const velocity = (t: number) =>
      t < share ? t / share : Math.pow(1 - (t - share) / (1 - share), hardness);
    const steps = 60_000;
    const positions = [0];
    for (let step = 1; step <= steps; step++) {
      const t = (step - 0.5) / steps;
      positions.push((positions.at(-1) as number) + velocity(t) / steps);
    }
    const total = positions.at(-1) as number;
    const samples = Array.from({ length: 61 }, (_, index) =>
      Number(((positions[index * 1000] as number) / total).toFixed(4)),
    );
    return `linear(${samples.join(', ')})`;
  }

  async function intoTheNextYear() {
    const rendered = await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(button('Next'));
    await shown();
    await user().click(button('Next'));
    return rendered;
  }

  it('pushes the next year group in from the right while the last one leaves to the left', async () => {
    const { container } = await intoTheNextYear();

    expect(showing()).toBe(preview(ids.a2023));
    expect(within(story()).getByRole('status')).toHaveTextContent('3 years ago, today');
    expect(fromMemory(leavingPicture())).toBe(preview(ids.b2025));
    expect(leaving()).toHaveTextContent('1 year ago, today');
    expect(leavingSegments()).toEqual(['seen', 'seen']);
    expect(rail().style.transform).toBe('translateX(100%)');
    expect(leaving()).not.toHaveTextContent('Live');
    expect(screen.queryByText('2023')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();

    await advance(150);
    expect(leaving()).not.toBeNull();
    await advance(150);
    expect(rail().style.transform).toBe('');
    await advance(16);
    expect(leaving()).toBeNull();
  });

  const pauseLabelIn = (top: Element | null | undefined) =>
    top?.querySelector('[aria-label="Play"], [aria-label="Pause"]')?.getAttribute('aria-label');

  it.each([
    ['Star', 'Play', 'Pause'],
    ['Pause', 'Play', 'Play'],
  ])(
    'keeps the bar it leaves as %s left it, %s, beside the new one, %s',
    async (press, left, next) => {
      server.use(interactionAnswers([]));
      await openStory('/day/2026-11-11?year=2023');
      await shown();
      await user().click(button(press));

      await user().click(button('Next'));

      expect(pauseLabelIn(leaving())).toBe(left);
      expect(button(next)).toBeVisible();
      await pushLands();
    },
  );

  it.each([
    ['Star', 'Pause'],
    ['Pause', 'Play'],
  ])('shows on a swipe after %s the bar of the next year with %s', async (press, label) => {
    server.use(interactionAnswers([]));
    await openStory('/day/2026-11-11?year=2023');
    await shown();
    await user().click(button(press));

    const release = await drag(-200, 0);

    expect([...track().querySelectorAll('[inert]')].map(pauseLabelIn)).toEqual([label, label]);
    await release();
  });

  it('slides over 300 ms on the shove curve', async () => {
    await intoTheNextYear();

    expect(rail().style.getPropertyValue('animation-timing-function')).toBe(shoveCurve());
    await advance(299);
    expect(rail().style.transform).toBe('translateX(100%)');
    await advance(1);
    expect(rail().style.transform).toBe('');
  });

  it('pushes an earlier year group in from the left', async () => {
    await openStory('/day/2026-11-11?year=2023');
    await shown();

    await user().click(button('Previous'));

    expect(await shown()).toBe(preview(ids.b2025));
    expect(fromMemory(leavingPicture())).toBe(preview(ids.a2023));
    expect(leavingSegments()).toEqual(['next']);
    expect(rail().style.transform).toBe('translateX(-100%)');
    expect(bottomBars().map((bar) => bar.style.transform)).toEqual(['translateX(100cqw)', '']);
    await pushLands();
    expect(leaving()).toBeNull();
  });

  it('fades the bottom bar out and in where it is while the year slides', async () => {
    await intoTheNextYear();

    expect(bottomBars()).toHaveLength(2);
    const [bar, old] = bottomBars() as [HTMLElement, HTMLElement];
    expect(bar.closest('[inert]')).toBeNull();
    expect(old.closest('[inert]')).not.toBeNull();
    expect((leaving() as Element).contains(old)).toBe(false);
    expect(bar.style.transform).toBe('translateX(-100cqw)');
    expect(bar.style.getPropertyValue('animation-timing-function')).toBe(shoveCurve());
    expect([bar.style.opacity, old.style.opacity]).toEqual(['0', '1']);
    expect(old.style.transform).toBe('');
    await advance(149);
    expect([bar.style.opacity, old.style.opacity]).toEqual(['0', '1']);
    await advance(1);
    expect([bar.style.opacity, old.style.opacity]).toEqual(['0', '0']);
    await advance(149);
    expect([bar.style.opacity, bar.style.transform]).toEqual(['0', 'translateX(-100cqw)']);
    await advance(1);
    expect([bar.style.opacity, bar.style.transform]).toEqual(['', '']);
    await advance(16);
    expect(bottomBars()).toEqual([bar]);
  });

  it('leaves the segments before its memory full and its own empty when going back', async () => {
    await openStory('/day/2026-11-11?year=2021');
    await shown();
    await user().click(button('Next'));
    await shown();

    await user().keyboard('{Shift>}{ArrowLeft}{/Shift}');

    expect(showing()).toBe(preview(ids.a2023));
    expect(fromMemory(leavingPicture())).toBe(preview(ids.b2021));
    expect(leavingSegments()).toEqual(['seen', 'next']);
  });

  it('keeps the picture it leaves after a jump to the next year group', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();

    await user().keyboard('{Shift>}{ArrowRight}{/Shift}');
    await advance(0);

    expect(showing()).toBe(preview(ids.a2023));
    expect(fromMemory(leavingPicture())).toBe(preview(ids.a2025));
  });

  it('keeps the Live pill of a Live Photo it leaves', async () => {
    flashback.years = [
      yearGroup(
        2025,
        memory(ids.a2025, 2025, {
          mediaType: 'LivePhoto',
          livePhotoVideoUrl: proxyPath(ids.b2025, 'video'),
        }),
      ),
      yearGroup(2023, memory(ids.a2023, 2023)),
    ];
    await openStory('/day/2026-11-11?year=2025');
    await shown();

    await user().click(button('Next'));

    expect(leaving()).toHaveTextContent('Live');
    expect(within(story()).queryByRole('button', { name: 'Play Live Photo' })).toBeNull();
  });

  it('ignores taps and keys while it slides, holds the progress still, and plays on once landed', async () => {
    await intoTheNextYear();

    await user().click(button('Next'));
    await user().click(button('Previous'));
    await user().keyboard('{ArrowRight}{Shift>}{ArrowRight}{/Shift} ');
    expect(showing()).toBe(preview(ids.a2023));
    expect(liveSegment().style.animationPlayState).toBe('paused');
    expect(button('Pause')).toBeVisible();

    await pushLands();
    expect(liveSegment().style.animationPlayState).toBe('running');
    await advance(4999);
    expect(showing()).toBe(preview(ids.a2023));
    await advance(1);
    expect(showing()).toBe(preview(ids.a2021));
  });

  it('holds a video still while it slides in, and plays it once landed', async () => {
    flashback.years = [
      yearGroup(2025, memory(ids.a2025, 2025)),
      yearGroup(
        2023,
        memory(ids.a2023, 2023, {
          mediaType: 'Video',
          durationSeconds: 12,
          proxies: {
            thumbnail: proxyPath(ids.a2023, 'thumbnail'),
            preview: proxyPath(ids.a2023, 'preview'),
            compactPreview: null,
            video: proxyPath(ids.a2023, 'video'),
          },
        }),
      ),
    ];
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    const play = vi.spyOn(HTMLMediaElement.prototype, 'play');

    await user().click(button('Next'));
    await advance(0);
    expect(story().querySelector('video')?.getAttribute('src')).toBe(proxyUrl(ids.a2023, 'video'));
    expect(play).not.toHaveBeenCalled();

    await pushLands();
    expect(play).toHaveBeenCalled();
  });

  it.each([
    ['the close button', () => user().click(button('Close'))],
    ['Escape', () => user().keyboard('{Escape}')],
  ])('closes at once with %s while it slides', async (_, close) => {
    const { router } = await intoTheNextYear();

    await close();
    await advance(0);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(router.state.location.href).toBe('/');
  });

  it('settles a swipe into the next year group as before, with no push', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await user().click(button('Next'));
    await shown();

    await swipe(-60, 0);

    expect(showing()).toBe(preview(ids.a2023));
    expect(leaving()).toBeNull();
    await user().click(button('Next'));
    expect(showing()).toBe(preview(ids.a2021));
  });

  it('cuts to the next year group when the account has the year change off', async () => {
    server.use(refreshSucceeds(sessionWith({ storyYearChangeEnabled: false })));

    await intoTheNextYear();

    expect(showing()).toBe(preview(ids.a2023));
    expect(leaving()).toBeNull();
    await user().click(button('Next'));
    expect(showing()).toBe(preview(ids.a2021));
  });

  it('cuts once the account turns the year change off while the story plays', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2025');
    await shown();

    act(() => {
      router.options.context.api.session.revise({
        ...miraSession.user,
        storyYearChangeEnabled: false,
      });
    });
    await user().keyboard('{Shift>}{ArrowRight}{/Shift}');

    expect(showing()).toBe(preview(ids.a2023));
    expect(leaving()).toBeNull();
  });

  it('cuts to the next year group under reduced motion', async () => {
    reduceMotion();

    await intoTheNextYear();

    expect(showing()).toBe(preview(ids.a2023));
    expect(leaving()).toBeNull();
    await user().click(button('Next'));
    expect(showing()).toBe(preview(ids.a2021));
  });
});
