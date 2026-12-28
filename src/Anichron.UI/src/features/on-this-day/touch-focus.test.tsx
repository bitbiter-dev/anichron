import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { act } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { askToLeave } from '../../test/browser-history';
import { refreshSucceeds } from '../../test/handlers/auth';
import {
  memory,
  onThisDayAnswers,
  proxyPath,
  recentDaysAnswers,
  recentDaysOf,
  yearGroup,
} from '../../test/handlers/flashbacks';
import { renderApp } from '../../test/render-app';
import { secondFinger } from '../../test/second-finger';
import { server } from '../../test/server';
import { advance, user } from '../../test/time';
import { touchWithoutClick } from '../../test/touch';

const days: Record<string, string> = {
  '2026-11-10': '0199a1b2-c3d4-7e5f-8a9b-000000001110',
  '2026-11-08': '0199a1b2-c3d4-7e5f-8a9b-000000001108',
};
const yearsOf = (date: string) => {
  const id = days[date];
  return id === undefined
    ? []
    : [yearGroup(2025, memory(id, 2025), memory(id.replace('0199', '0198'), 2025))];
};

beforeEach(() => {
  vi.setSystemTime(new Date(2026, 10, 11, 8));
  server.use(
    refreshSucceeds(),
    onThisDayAnswers(yearsOf),
    recentDaysAnswers(recentDaysOf(yearsOf)),
  );
});

const day = (name: string) => screen.findByRole('link', { name: `${name}, not seen yet` });
const story = () => screen.getByRole('dialog');
const button = (name: string) => within(story()).getByRole('button', { name });
const rings = () => [...story().querySelectorAll('[class*="focus-ring"]')];

async function opened() {
  await screen.findByRole('dialog');
  await waitFor(() => {
    expect(story().querySelector('img[src^="memory:"]')).not.toBeNull();
  });
  await advance(100);
}

async function openByTouch(beforeTouch: () => unknown = () => undefined) {
  const rendered = renderApp('/');
  const link = await day('8 Nov');
  beforeTouch();
  await touchWithoutClick(link)([link]);
  await opened();
  return rendered;
}

describe('a touch the browser sends no click for', () => {
  it('opens a story with its pause button focused and no ring', async () => {
    const { container } = await openByTouch();

    expect(button('Pause')).toHaveFocus();
    expect(rings()).toEqual([]);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('shows no ring in a page that was about to be left and stayed', async () => {
    await openByTouch(askToLeave);

    expect(button('Pause')).toHaveFocus();
    expect(rings()).toEqual([]);
  });

  it.each([
    ['Pause', 0],
    ['Next', 0],
    ['Previous', 0],
    ['Pause', 600],
    ['Next', 600],
    ['Previous', 600],
  ])('shows no ring on %s after %i ms', async (name, heldMilliseconds) => {
    await openByTouch();
    const control = button(name);

    await touchWithoutClick(control)([control], heldMilliseconds);
    act(() => {
      control.blur();
      control.focus();
    });

    expect(control).toHaveFocus();
    expect(rings()).toEqual([]);
  });

  it.each([
    ['a photo', {}],
    [
      'a Live Photo',
      {
        mediaType: 'LivePhoto' as const,
        livePhotoVideoUrl: proxyPath('0199a1b2-c3d4-7e5f-8a9b-0000000d1108', 'video'),
      },
    ],
    [
      'a burst',
      { burst: { burstId: '0199a1b2-c3d4-7e5f-8a9b-0000000e1108', isCover: true, count: 3 } },
    ],
  ])(
    'shows no ring on the pause button or the tap zones after a tap on the middle of %s',
    async (_, kind) => {
      const shown = (date: string) =>
        yearsOf(date).map(({ year, assets }) =>
          yearGroup(year, ...assets.map((asset) => ({ ...asset, ...kind }))),
        );
      server.use(onThisDayAnswers(shown), recentDaysAnswers(recentDaysOf(shown)));
      await openByTouch();
      const middle = button('Previous').nextElementSibling as Element;

      await touchWithoutClick(middle)([middle]);

      expect(rings()).toEqual([]);
      for (const name of ['Pause', 'Previous', 'Next']) {
        act(() => {
          button(name).focus();
        });
        expect(rings()).toEqual([]);
      }
    },
  );

  it('shows no ring after two fingers at once in a story', async () => {
    await openByTouch();
    const [previous, next] = [button('Previous'), button('Next')];

    await touchWithoutClick(previous, next)([previous, next]);

    expect(rings()).toEqual([]);
  });

  it.each(['Pause', 'Next', 'Previous'])(
    'still shows the ring on %s once a key is pressed',
    async (name) => {
      await openByTouch();
      const control = button(name);
      act(() => {
        control.focus();
      });

      await user().keyboard('{Tab}{Shift>}{Tab}{/Shift}');
      act(() => {
        control.focus();
      });

      expect(rings()).toEqual([control]);
    },
  );

  it('leaves the ring to the keyboard when a script clicks after a key', async () => {
    await openByTouch();
    await user().keyboard('{Tab}');

    fireEvent.click(button('Next'), { detail: 0 });
    act(() => {
      button('Next').focus();
    });

    expect(rings()).toEqual([button('Next')]);
  });
});

describe('a story opened without a touch', () => {
  it('shows the ring on a button a script clicks', async () => {
    renderApp('/day/2026-11-08');
    await opened();

    fireEvent.click(button('Next'), { detail: 0 });
    act(() => {
      button('Next').focus();
    });

    expect(rings()).toEqual([button('Next')]);
  });
});

describe('two fingers on two stories', () => {
  it.each([
    ['first', [0, 1]],
    ['last', [1, 0]],
  ] as const)('open only the first one pressed, lifted %s, with no ring', async (_, order) => {
    const { router } = renderApp('/');
    const links = [await day('8 Nov'), await day('Yesterday')] as const;

    await touchWithoutClick(...links)(order.map((index) => links[index]));
    await opened();

    expect(router.state.location.pathname).toBe('/day/2026-11-08');
    expect(rings()).toEqual([]);
    router.history.back();
    await advance(1000);
    expect(router.state.location.pathname).toBe('/');
  });

  it('open the next one touched once the first finger has lifted, even while the second still rests', async () => {
    const { router } = renderApp('/');
    const [link, other] = [await day('8 Nov'), await day('Yesterday')];
    const at = { clientX: 200, clientY: 300 };
    fireEvent.pointerDown(document.body, { pointerId: 1, isPrimary: true, pointerType: 'touch' });
    secondFinger(at).down(other);
    fireEvent.pointerUp(document.body, { pointerId: 1, isPrimary: true, pointerType: 'touch' });

    await secondFinger(at, 3).tap(link);
    await opened();

    expect(router.state.location.pathname).toBe('/day/2026-11-08');
  });
});
