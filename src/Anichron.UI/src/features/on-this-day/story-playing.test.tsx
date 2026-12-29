import { fireEvent, screen, within, waitFor } from '@testing-library/react';
import { act } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { Memory } from '../../api/memories';
import { axeResults } from '../../test/axe';
import { memory, proxyPath, yearGroup } from '../../test/handlers/flashbacks';
import { renderApp } from '../../test/render-app';
import { becomes } from '../../test/visibility';
import { advance, user } from '../../test/time';
import {
  ids,
  preview,
  storyName,
  flashback,
  todayCard,
  story,
  button,
  showing,
  landing,
  pushLands,
  middle,
  allOnScreen,
  onScreen,
  segment,
  segmentStates,
  picture,
  shown,
  openLanding,
  openStory,
  serveThreeYears,
  previewsNotPrefetched,
} from '../../test/story';

beforeEach(serveThreeYears);

describe('a story playing', () => {
  it('shows each memory for 5 s from the moment its picture is decoded', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await advance(9000);
    expect(await shown()).toBe(preview(ids.a2025));
    await advance(4999);
    expect(showing()).toBe(preview(ids.a2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('shows a memory without a preview for 5 s from the moment it is on screen', async () => {
    previewsNotPrefetched();
    const bare = (id: string) =>
      memory(id, 2025, {
        proxies: { thumbnail: null, preview: null, compactPreview: null, video: null },
      });
    flashback.years = [
      yearGroup(2025, bare(ids.a2025), memory(ids.b2025, 2025)),
      yearGroup(2023, bare(ids.a2023)),
      yearGroup(2021, memory(ids.a2021, 2021)),
    ];
    renderApp('/day/2026-11-11?year=2025');
    await screen.findByRole('dialog', { name: storyName });
    await waitFor(() => {
      expect(allOnScreen('ol > li')).toHaveLength(2);
    });
    expect(picture()).toBeNull();

    await advance(5000);
    expect(await shown()).toBe(preview(ids.b2025));
    await advance(5000);
    expect(picture()).toBeNull();
    expect(within(story()).getByText('3 years ago, today')).toBeVisible();
    await advance(4999);
    expect(picture()).toBeNull();
    await advance(1);
    expect(await shown()).toBe(preview(ids.a2021));
  });

  it('counts a picture that loads but fails to decode as shown', async () => {
    await openStory('/day/2026-11-11?year=2025');
    vi.spyOn(HTMLImageElement.prototype, 'decode').mockRejectedValue(new Error('EncodingError'));

    await shown();
    await advance(5000);

    expect(showing()).toBe(preview(ids.b2025));
  });

  it('plays year group after year group, and rests on the last memory until moved on', async () => {
    const { router } = await openLanding();
    fireEvent.click(todayCard());
    await screen.findByRole('dialog', { name: storyName });

    const played: (string | null)[] = [];
    const labels: (string | null)[] = [];
    for (const sliding of [0, 0, landing, landing, 0]) {
      await advance(sliding);
      labels.push(within(story()).queryByRole('status')?.textContent ?? null);
      played.push(await shown());
      await advance(5000);
    }

    expect(played).toEqual([
      preview(ids.a2025),
      preview(ids.b2025),
      preview(ids.a2023),
      preview(ids.a2021),
      preview(ids.b2021),
    ]);
    expect(labels).toEqual([
      '1 year ago, today',
      '1 year ago, today',
      '3 years ago, today',
      '5 years ago, today',
      '5 years ago, today',
    ]);
    await advance(60_000);
    expect(showing()).toBe(preview(ids.b2021));
    expect(segmentStates()).toEqual(['seen', 'seen']);

    await user().click(button('Next'));
    await advance(0);
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(router.state.location.href).toBe('/');
    expect(router.history.canGoBack()).toBe(false);
    expect(screen.getByRole('link', { name: 'On This Day, 11 Nov, seen' })).toBeVisible();
  });

  it('rests on the last memory of a reloaded story too', async () => {
    await openStory('/day/2026-11-11?year=2021');
    await shown();
    await advance(5000);
    await shown();
    await advance(60_000);

    expect(story()).toBeVisible();
    expect(showing()).toBe(preview(ids.b2021));
  });

  it('rests on the last memory when played again with the pause button', async () => {
    await openStory('/day/2026-11-11?year=2021');
    await shown();
    await advance(5000);
    await shown();
    await advance(5000);

    await user().click(button('Pause'));
    await user().click(button('Play'));
    await advance(60_000);

    expect(showing()).toBe(preview(ids.b2021));
    expect(segment(1).getAttribute('data-state')).toBe('seen');
  });

  it('rests with the one segment of a year group of one memory full', async () => {
    flashback.years = [yearGroup(2023, memory(ids.a2023, 2023))];
    await openStory('/day/2026-11-11?year=2023');
    await shown();
    await advance(5000);

    expect(showing()).toBe(preview(ids.a2023));
    expect(segment(0).getAttribute('data-state')).toBe('seen');
  });

  it('keeps a paused segment where it stopped', async () => {
    await openStory('/day/2026-11-11?year=2021');
    await shown();
    await user().click(button('Pause'));

    expect(segment(0).getAttribute('data-state')).toBe('playing');
    expect(segment(0)).toHaveStyle({ animationPlayState: 'paused' });
  });

  it('plays again from the last memory when going back', async () => {
    await openStory('/day/2026-11-11?year=2021');
    await shown();
    await advance(5000);
    await shown();
    await advance(5000);

    await user().click(button('Previous'));
    await shown();
    await advance(5000);

    expect(await shown()).toBe(preview(ids.b2021));
    expect(segment(1)).toHaveStyle({ animationPlayState: 'running' });
  });

  it('holds the progress of a memory still until its picture is decoded', async () => {
    previewsNotPrefetched();
    await openStory('/day/2026-11-11?year=2025');

    expect(segmentStates()).toEqual(['playing', 'next']);
    expect(segment(0).style.animationDuration).toBe('5000ms');
    expect(segment(0).style.animationPlayState).toBe('paused');
    await shown();
    expect(segment(0).style.animationPlayState).toBe('running');
    await advance(5000);
    expect(segment(1).style.animationPlayState).toBe('paused');
    expect(segmentStates()).toEqual(['seen', 'playing']);
    await shown();
    await advance(5000);
    expect(segment(0).style.animationPlayState).toBe('paused');
  });

  it('shows one progress segment per memory of the current year group', async () => {
    await openStory('/day/2026-11-11?year=2025');
    expect(allOnScreen('ol > li')).toHaveLength(2);

    for (let memories = 0; memories < 2; memories++) {
      await shown();
      await advance(5000);
    }
    await pushLands();

    expect(allOnScreen('ol > li')).toHaveLength(1);
  });

  it('keeps its order while open, even when the day changes on the server', async () => {
    await openStory('/day/2026-11-11?year=2025');
    flashback.years = [yearGroup(2025, memory(ids.b2025, 2025), memory(ids.a2025, 2025))];
    act(() => {
      becomes('visible');
    });
    await advance(0);
    expect(flashback.requested).toHaveLength(2);

    await shown();
    await advance(5000);
    expect(await shown()).toBe(preview(ids.b2025));
    await advance(5000);
    expect(showing()).toBe(preview(ids.a2023));
  });

  it('keeps its day across midnight', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2025');

    vi.setSystemTime(new Date(2027, 0, 1, 0, 1));
    act(() => {
      becomes('visible');
    });
    await advance(0);

    expect(screen.getByRole('dialog', { name: storyName })).toBeVisible();
    expect(within(story()).getByRole('status').textContent).toBe('1 year ago, today');
    expect(router.state.location.href).toBe('/day/2026-11-11?year=2025');
  });
});

describe('pausing a story', () => {
  it('focuses the pause button when the story opens', async () => {
    await openLanding();
    fireEvent.click(todayCard());
    await screen.findByRole('dialog', { name: storyName });
    await advance(16);

    expect(button('Pause')).toHaveFocus();
  });

  it('pauses with the pause button and plays on from where it stopped', async () => {
    const { container } = await openStory('/day/2026-11-11?year=2025');
    await shown();
    await advance(3000);

    await user().click(button('Pause'));
    await advance(30_000);
    expect(showing()).toBe(preview(ids.a2025));
    expect(await axeResults(container)).toHaveNoViolations();

    await user().click(button('Play'));
    await advance(1999);
    expect(showing()).toBe(preview(ids.a2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('focuses the pause button of a reloaded story once its day arrives', async () => {
    await openStory('/day/2026-11-11?year=2025');

    expect(button('Pause')).toHaveFocus();
  });

  it('keeps a paused story paused when moving, with a full 5 s for each memory', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await advance(3000);
    await user().click(button('Pause'));

    await user().click(button('Next'));
    await shown();
    await advance(30_000);
    expect(showing()).toBe(preview(ids.b2025));
    expect(button('Play')).toBeVisible();

    await user().click(button('Play'));
    await advance(4999);
    expect(showing()).toBe(preview(ids.b2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.a2023));
  });

  it('pauses twice in one memory and keeps what was left each time', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();

    for (const played of [1000, 2000]) {
      await advance(played);
      await user().click(button('Pause'));
      await advance(10_000);
      await user().click(button('Play'));
    }
    await advance(1999);
    expect(showing()).toBe(preview(ids.a2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('starts the clock of a paused memory only once it is played and its picture decoded', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await user().click(button('Pause'));
    await shown();
    await advance(10_000);
    expect(showing()).toBe(preview(ids.a2025));

    await user().click(button('Play'));
    await advance(4999);
    expect(showing()).toBe(preview(ids.a2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('holds the progress segment still while paused', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    const segment = () => onScreen('ol > li > span') as HTMLElement;
    const first = segment();

    await user().click(button('Pause'));
    expect(segment().style.animationPlayState).toBe('paused');
    await user().click(button('Play'));
    expect(segment().style.animationPlayState).toBe('running');
    expect(segment()).toBe(first);
  });

  it('toggles with Space from the focused pause button', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();

    await user().keyboard(' ');
    await advance(10_000);
    expect(showing()).toBe(preview(ids.a2025));
    expect(button('Play')).toHaveFocus();

    await user().keyboard(' ');
    await advance(5000);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('toggles with Space while no button has focus', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    act(() => {
      story().focus();
    });

    await user().keyboard(' ');
    await advance(10_000);
    expect(showing()).toBe(preview(ids.a2025));
    expect(button('Play')).toBeVisible();

    await user().keyboard(' ');
    await advance(5000);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it.each(['{Shift>} {/Shift}', '{Control>} {/Control}', '{Alt>} {/Alt}', '{Meta>} {/Meta}', 'p'])(
    'does not toggle with %s',
    async (keys) => {
      await openStory('/day/2026-11-11?year=2025');
      await shown();
      act(() => {
        story().focus();
      });

      await user().keyboard(keys);
      await advance(5000);

      expect(showing()).toBe(preview(ids.b2025));
    },
  );

  it('goes back with Space on a focused Previous button and keeps playing', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await user().click(button('Next'));
    act(() => {
      button('Previous').focus();
    });

    await user().keyboard(' ');
    await shown();
    await advance(5000);

    expect(showing()).toBe(preview(ids.b2025));
  });

  it('toggles once while Space is held down', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    act(() => {
      story().focus();
    });

    await user().keyboard('{ >2}');
    await advance(10_000);

    expect(showing()).toBe(preview(ids.a2025));
  });

  it('pauses while held and hides the controls but the years ago, and plays on when released', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await advance(1000);
    const pointer = user();

    await pointer.pointer({ keys: '[MouseLeft>]', target: button('Next') });
    await advance(30_000);
    expect(showing()).toBe(preview(ids.a2025));
    expect(within(story()).queryByRole('button', { name: 'Pause' })).toBeNull();
    expect(within(story()).queryByRole('button', { name: 'Close' })).toBeNull();
    expect(within(story()).getByText('1 year ago, today')).toBeVisible();
    expect(story().querySelector('ol')).toBeVisible();
    expect(segment(0)).toHaveStyle({ animationPlayState: 'paused' });

    await pointer.pointer({ keys: '[/MouseLeft]', target: button('Next') });
    expect(button('Pause')).toBeVisible();
    await advance(3499);
    expect(showing()).toBe(preview(ids.a2025));
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it.each([
    ['the middle', middle],
    ['Previous', () => button('Previous')],
  ])('neither moves nor stays paused after a hold on %s', async (_, zone) => {
    previewsNotPrefetched();
    await openStory('/day/2026-11-11?year=2025');
    await user().click(button('Next'));
    await shown();
    const pointer = user();

    await pointer.pointer({ keys: '[MouseLeft>]', target: zone() });
    await advance(10_000);
    await pointer.pointer({ keys: '[/MouseLeft]', target: zone() });

    expect(showing()).toBe(preview(ids.b2025));
    await advance(4499);
    expect(showing()).toBe(preview(ids.b2025));
    await advance(1);
    expect(await shown()).toBe(preview(ids.a2023));
  });

  it('moves on a press shorter than a hold', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    const pointer = user();

    await pointer.pointer({ keys: '[MouseLeft>]', target: button('Next') });
    await advance(499);
    await pointer.pointer({ keys: '[/MouseLeft]', target: button('Next') });

    expect(showing()).toBe(preview(ids.b2025));
  });

  it('plays on when the browser cancels a hold', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().pointer({ keys: '[MouseLeft>]', target: button('Next') });
    await advance(10_000);

    fireEvent.pointerCancel(window, { pointerId: 1 });
    await advance(4499);
    expect(showing()).toBe(preview(ids.a2025));
    expect(button('Pause')).toBeVisible();
    await advance(1);
    expect(showing()).toBe(preview(ids.b2025));
  });

  it('stays paused by the pause button when a hold is released', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    await user().click(button('Pause'));
    const pointer = user();

    await pointer.pointer({ keys: '[MouseLeft>]', target: middle() });
    await advance(1000);
    await pointer.pointer({ keys: '[/MouseLeft]', target: middle() });
    await advance(30_000);

    expect(showing()).toBe(preview(ids.a2025));
    expect(button('Play')).toBeVisible();
  });

  it('pauses again with the button after a hold', async () => {
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    const pointer = user();
    await pointer.pointer({ keys: '[MouseLeft>]', target: middle() });
    await advance(1000);
    await pointer.pointer({ keys: '[/MouseLeft]', target: middle() });

    await user().click(button('Pause'));
    fireEvent.pointerUp(window, { pointerId: 1 });
    await advance(30_000);

    expect(showing()).toBe(preview(ids.a2025));
  });

  it('stays closed when a hold is released after closing', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2021');
    await user().click(button('Next'));
    await shown();
    await user().pointer({ keys: '[MouseLeft>]', target: middle() });
    await advance(1000);
    fireEvent.keyDown(story(), { key: 'Escape' });
    await advance(0);
    const closed = router.history.location.state.__TSR_key;

    fireEvent.pointerUp(window, { pointerId: 1 });
    await advance(5000);

    expect(router.history.location.state.__TSR_key).toBe(closed);
  });
});

describe('a story for a screen reader', () => {
  const named = (name: string) => within(story()).getByRole('img', { name });

  it('names each memory by its kind, year and place in its year group', async () => {
    const withVideo = (id: string, mediaType: Exclude<Memory['mediaType'], 'Image'>) =>
      memory(id, 2021, {
        mediaType,
        proxies: {
          thumbnail: null,
          preview: proxyPath(id, 'preview'),
          compactPreview: null,
          video: proxyPath(id, 'video'),
        },
      });
    flashback.years = [
      yearGroup(2025, memory(ids.a2025, 2025), memory(ids.b2025, 2025)),
      yearGroup(2021, withVideo(ids.a2021, 'Video'), withVideo(ids.b2021, 'LivePhoto')),
    ];
    const { container } = await openStory('/day/2026-11-11?year=2025');

    expect(named('Photo, 2025, 1 of 2')).toContainElement(picture());
    await user().click(button('Next'));
    expect(named('Photo, 2025, 2 of 2')).toBeVisible();
    await user().click(button('Next'));
    expect(named('Video, 2021, 1 of 2')).toBeVisible();
    await pushLands();
    await user().click(button('Next'));
    expect(named('Live Photo, 2021, 2 of 2')).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('names a memory without a preview too', async () => {
    flashback.years = [
      yearGroup(
        2023,
        memory(ids.a2023, 2023, {
          proxies: { thumbnail: null, preview: null, compactPreview: null, video: null },
        }),
      ),
    ];
    renderApp('/day/2026-11-11?year=2023');

    expect(
      await within(await screen.findByRole('dialog')).findByRole('img', {
        name: 'Photo, 2023, 1 of 1',
      }),
    ).toBeVisible();
  });

  it('announces a new year group politely, and not each memory', async () => {
    await openStory('/day/2026-11-11?year=2025');
    const announcer = within(story()).getByRole('status');
    expect(announcer).toHaveTextContent('1 year ago, today');

    await user().click(button('Next'));
    expect(within(story()).getByRole('status')).toBe(announcer);
    expect(announcer).toHaveTextContent('1 year ago, today');
    await user().click(button('Next'));
    expect(announcer).toHaveTextContent('3 years ago, today');
  });
});
