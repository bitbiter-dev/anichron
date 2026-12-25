import { fireEvent, screen, within, waitFor } from '@testing-library/react';
import { act } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { problemResponse, refreshSucceeds } from '../../test/handlers/auth';
import {
  hold,
  memory,
  onThisDayAnswers,
  proxyUrl,
  recentDaysAnswers,
  recentDaysOf,
  type RecentWindow,
  yearGroup,
} from '../../test/handlers/flashbacks';
import { keptSource } from '../../test/object-urls';
import { holdPicture } from '../../test/pictures';
import { holdProxy } from '../../test/handlers/proxies';
import { renderApp } from '../../test/render-app';
import { server } from '../../test/server';
import { shadeOf, solidHash, splitHash } from '../../test/shades';
import { becomes } from '../../test/visibility';
import { advance } from '../../test/time';

const id = (date: string, n = 0) =>
  `0199a1b2-c3d4-7e5f-8a9b-${String(n)}000${date.replaceAll('-', '')}`;
const thumbnail = (assetId: string) => proxyUrl(assetId, 'thumbnail');

let requested: RecentWindow[];
let dayRequests: string[];
let days: Record<string, ReturnType<typeof yearGroup>[]>;
let answer: (window: RecentWindow) => Response | null | Promise<Response | null>;

const onDay = (date: string, year: number, seed = 0, first: Parameters<typeof memory>[2] = {}) =>
  yearGroup(year, memory(id(date, seed), year, first), memory(id(date, seed + 1), year));

function onEachDay(month: string, first: number, last: number, year: number) {
  for (let day = first; day <= last; day++) {
    const date = `${month}${String(day).padStart(2, '0')}`;
    days[date] = [onDay(date, year)];
  }
}

const tray = () => screen.getByRole('list', { name: 'Recent days' });
const circles = () => within(tray()).queryAllByRole('link');
const items = () =>
  within(tray())
    .getAllByRole('listitem')
    .map((item) => item.textContent);
const pictureIn = (element: HTMLElement) => element.querySelector('img');
const firstPage = { before: '2026-11-11', since: '2026-11-05', limit: 6 };
const later = (limit: number) => ({ before: '2026-11-05', since: '2025-11-12', limit });
const together = (...windows: RecentWindow[]) => {
  expect(requested.toSorted((a, b) => a.before.localeCompare(b.before))).toEqual(
    windows.toSorted((a, b) => a.before.localeCompare(b.before)),
  );
};

function holdPreview(assetId: string) {
  const { handler, release } = holdProxy(proxyUrl(assetId, 'preview'));
  server.use(handler);
  return { load: release };
}

beforeEach(() => {
  requested = [];
  dayRequests = [];
  days = {};
  answer = () => null;
  vi.setSystemTime(new Date(2026, 10, 11, 8));
  server.use(
    refreshSucceeds(),
    onThisDayAnswers((date) => {
      dayRequests.push(date);
      return days[date] ?? [];
    }),
    recentDaysAnswers(async (window) => {
      requested.push(window);
      return (await answer(window)) ?? recentDaysOf((date) => days[date] ?? [])(window);
    }),
  );
});

async function shownTray() {
  return within(await screen.findByRole('list', { name: 'Recent days' }));
}

describe('the recent days', () => {
  it('shows those of the last six days, newest first, each with its first memory, from one request', async () => {
    days = {
      '2026-11-11': [onDay('2026-11-11', 2025)],
      '2026-11-10': [onDay('2026-11-10', 2024), onDay('2026-11-10', 2020, 2)],
      '2026-11-08': [onDay('2026-11-08', 2022)],
      '2026-11-05': [onDay('2026-11-05', 2019)],
      '2026-11-04': [onDay('2026-11-04', 2019)],
    };
    const { container } = renderApp('/');

    expect(
      await (await shownTray()).findByRole('link', { name: '5 Nov, not seen yet' }),
    ).toBeVisible();
    expect(circles().map((circle) => circle.textContent)).toEqual(['Yesterday', '8 Nov', '5 Nov']);
    expect(circles().map((circle) => pictureIn(circle)?.getAttribute('src'))).toEqual([
      thumbnail(id('2026-11-10')),
      thumbnail(id('2026-11-08')),
      thumbnail(id('2026-11-05')),
    ]);
    expect(requested).toEqual([firstPage]);
    expect(dayRequests).toEqual(['2026-11-11']);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('badges only an unseen day, greying no picture', async () => {
    days = {
      '2026-11-10': [onDay('2026-11-10', 2024)],
      '2026-11-08': [onDay('2026-11-08', 2022)],
    };
    server.use(
      recentDaysAnswers(
        recentDaysOf(
          (date) => days[date] ?? [],
          (date) => date === '2026-11-08',
        ),
      ),
    );
    const { container } = renderApp('/');

    const unseen = await (
      await shownTray()
    ).findByRole('link', { name: 'Yesterday, not seen yet' });
    const seen = within(tray()).getByRole('link', { name: '8 Nov, seen' });
    expect(within(unseen).getByTestId('unseen-badge')).toBeInTheDocument();
    expect(within(seen).queryByTestId('unseen-badge')).toBeNull();
    expect(pictureIn(seen)).not.toHaveClass('grayscale');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('labels a day with its day and month on one line, as Yesterday is', async () => {
    days = {
      '2026-11-10': [onDay('2026-11-10', 2024)],
      '2026-11-08': [onDay('2026-11-08', 2022)],
    };
    renderApp('/');

    const day = await (await shownTray()).findByRole('link', { name: '8 Nov, not seen yet' });
    expect(within(day).getByText('8 Nov')).toBeVisible();
    expect(
      within(within(tray()).getByRole('link', { name: 'Yesterday, not seen yet' })).getByText(
        'Yesterday',
      ),
    ).toBeVisible();
  });

  it("shades each day in its own picture's dimmed colour, and one without a colour in none", async () => {
    days = {
      '2026-11-10': [onDay('2026-11-10', 2024, 1, { blurhash: solidHash([200, 100, 50]) })],
      '2026-11-08': [onDay('2026-11-08', 2022)],
    };
    renderApp('/');

    await (await shownTray()).findByRole('link', { name: '8 Nov, not seen yet' });
    expect(circles().map((circle) => shadeOf(circle))).toEqual(['rgb(120 60 30)', null]);
  });

  it("takes a day's shade from the lower half of its picture", async () => {
    days = {
      '2026-11-10': [
        onDay('2026-11-10', 2024, 1, { blurhash: splitHash([255, 0, 0], [0, 0, 255]) }),
      ],
    };
    renderApp('/');

    await (await shownTray()).findByRole('link', { name: 'Yesterday, not seen yet' });
    const [red, , blue] = (shadeOf(circles()[0] as HTMLElement) ?? '')
      .replace(/[^\d ]/g, '')
      .split(' ')
      .map(Number) as [number, number, number];
    expect(blue).toBeGreaterThan(2 * red);
  });

  it.each(['load', 'fail'] as const)(
    'shows the days only once the last of their pictures %ss',
    async (outcome) => {
      const thumbnailHeld = holdPicture(thumbnail(id('2026-11-08')));
      days = {
        '2026-11-10': [onDay('2026-11-10', 2024)],
        '2026-11-08': [onDay('2026-11-08', 2022)],
      };
      renderApp('/');
      await shownTray();
      await advance(1000);

      expect(circles()).toEqual([]);
      expect(tray()).toHaveAttribute('aria-busy', 'true');
      thumbnailHeld[outcome]();
      expect(
        await within(tray()).findByRole('link', { name: '8 Nov, not seen yet' }),
      ).toBeVisible();
      expect(circles().map((circle) => circle.textContent)).toEqual(['Yesterday', '8 Nov']);
      expect(tray()).toHaveAttribute('aria-busy', 'false');
    },
  );

  it('marks the tray busy, showing none of it, while its first days load', async () => {
    const held = hold();
    days['2026-11-09'] = [onDay('2026-11-09', 2021)];
    answer = async () => {
      await held.until;
      return Response.json({ days: recentDaysOf((date) => days[date] ?? [])(firstPage) });
    };
    const { container } = renderApp('/');
    await vi.waitFor(() => {
      expect(requested).toHaveLength(1);
    });
    await advance(1000);

    expect(tray()).toHaveAttribute('aria-busy', 'true');
    expect(within(tray()).queryAllByRole('listitem')).toEqual([]);
    expect(screen.queryByRole('button', { name: 'Earlier days' })).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();

    held.release();

    expect(await within(tray()).findByRole('link', { name: '9 Nov, not seen yet' })).toBeVisible();
    expect(tray()).toHaveAttribute('aria-busy', 'false');
  });

  it('shows one Try again in place of the days when they fail, and Try again loads them', async () => {
    days['2026-11-09'] = [onDay('2026-11-09', 2021)];
    answer = () => problemResponse(500, 'internal_error');
    const { container } = renderApp('/');
    await shownTray();

    await advance(8000);
    expect(items()).toEqual(["Try againCouldn't load", 'Earlier days']);
    expect(await axeResults(container)).toHaveNoViolations();

    answer = () => null;
    fireEvent.click(within(tray()).getByRole('button', { name: 'Try loading these days again' }));

    expect(await within(tray()).findByRole('link', { name: '9 Nov, not seen yet' })).toBeVisible();
    expect(within(tray()).queryByRole('button', { name: /Try/ })).toBeNull();
  });

  it('says Nothing in recent days next to Earlier days when the last six days have none', async () => {
    const { container } = renderApp('/');

    expect(await (await shownTray()).findByText('Nothing in recent days')).toBeVisible();
    expect(items()).toEqual(['Nothing in recent days', 'Earlier days']);
    expect(tray()).toHaveAttribute('aria-busy', 'false');
    expect(await screen.findByText('Nothing from this day in earlier years')).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('drops the message once an earlier day shows', async () => {
    days['2026-09-01'] = [onDay('2026-09-01', 2020)];
    renderApp('/');
    await (await shownTray()).findByText('Nothing in recent days');

    fireEvent.click(within(tray()).getByRole('button', { name: 'Earlier days' }));

    expect(await within(tray()).findByRole('link', { name: '1 Sep, not seen yet' })).toBeVisible();
    expect(items()).toEqual(['1 Sep', 'Nothing earlier']);
  });

  it.each([
    ['has memories', () => [onDay('2026-11-11', 2025)]],
    ['has none', () => []],
    ['failed', () => problemResponse(500, 'internal_error')],
  ])('shows the days whatever today turned out: today %s', async (_, today) => {
    days['2026-11-10'] = [onDay('2026-11-10', 2024)];
    server.use(onThisDayAnswers((date) => (date === '2026-11-11' ? today() : (days[date] ?? []))));
    renderApp('/');

    expect(
      await (await shownTray()).findByRole('link', { name: 'Yesterday, not seen yet' }),
    ).toBeVisible();
    expect(items()).toEqual(['Yesterday', 'Earlier days']);
  });

  it('shows the days without waiting for today', async () => {
    const todayHeld = hold();
    days['2026-11-10'] = [onDay('2026-11-10', 2024)];
    server.use(
      onThisDayAnswers(async (date) => {
        if (date === '2026-11-11') await todayHeld.until;
        return days[date] ?? [];
      }),
    );
    renderApp('/');

    expect(
      await (await shownTray()).findByRole('link', { name: 'Yesterday, not seen yet' }),
    ).toBeVisible();
    expect(tray()).toHaveAttribute('aria-busy', 'false');
    todayHeld.release();
  });

  it("opens a day's story at its newest year group, starting on the day's first memory", async () => {
    vi.setSystemTime(new Date(2027, 0, 1, 8));
    days = { '2026-12-31': [onDay('2026-12-31', 2024), onDay('2026-12-31', 2020, 2)] };
    const { router } = renderApp('/');

    fireEvent.click(
      await (await shownTray()).findByRole('link', { name: 'Yesterday, not seen yet' }),
    );

    const story = await screen.findByRole('dialog', { name: 'Flashback from December 31' });
    expect(router.state.location.href).toBe('/day/2026-12-31?year=2024');
    expect(await within(story).findByText('2 years ago (2024)')).toBeVisible();
    await vi.waitFor(() => {
      expect(story.querySelector('img[src^="memory:"]')?.getAttribute('src')).toBe(
        keptSource(proxyUrl(id('2026-12-31'), 'preview')),
      );
    });
  });

  it('opens a tapped day at once on the thumbnail it showed, while its first picture loads', async () => {
    days = { '2026-11-10': [onDay('2026-11-10', 2024)] };
    renderApp('/');
    const tapped = await (
      await shownTray()
    ).findByRole('link', { name: 'Yesterday, not seen yet' });
    const pictureHeld = holdPreview(id('2026-11-10'));

    fireEvent.click(tapped);

    const story = await screen.findByRole('dialog');
    await within(story).findByText('2 years ago (2024)');
    expect(story.querySelector('img')).toHaveAttribute('src', thumbnail(id('2026-11-10')));
    pictureHeld.load();
  });

  it('shows a tapped day loading until its first picture is loaded, then opens on it', async () => {
    days = { '2026-11-10': [onDay('2026-11-10', 2024)], '2026-11-09': [onDay('2026-11-09', 2023)] };
    holdPicture(thumbnail(id('2026-11-10'))).fail();
    renderApp('/');
    const tapped = await (
      await shownTray()
    ).findByRole('link', { name: 'Yesterday, not seen yet' });
    expect(tapped).toHaveAttribute('aria-busy', 'false');
    const pictureHeld = holdPreview(id('2026-11-10'));

    fireEvent.click(tapped);
    await advance(1000);

    expect(tapped).toHaveAttribute('aria-busy', 'true');
    expect(within(tray()).getByRole('link', { name: '9 Nov, not seen yet' })).toHaveAttribute(
      'aria-busy',
      'false',
    );
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(dayRequests).toEqual(['2026-11-11']);
    pictureHeld.load();
    expect(await screen.findByRole('dialog')).toBeVisible();
    expect(tapped).toHaveAttribute('aria-busy', 'false');
  });

  it('shows an earlier day loading until its first picture is loaded', async () => {
    days = { '2026-11-10': [onDay('2026-11-10', 2024)], '2026-10-31': [onDay('2026-10-31', 2023)] };
    holdPicture(thumbnail(id('2026-10-31'))).fail();
    renderApp('/');
    fireEvent.click(await (await shownTray()).findByRole('button', { name: /Earlier days/ }));
    const tapped = await within(tray()).findByRole('link', { name: '31 Oct, not seen yet' });
    const pictureHeld = holdPreview(id('2026-10-31'));

    fireEvent.click(tapped);
    await advance(1000);

    expect(tapped).toHaveAttribute('aria-busy', 'true');
    pictureHeld.load();
    expect(await screen.findByRole('dialog')).toBeVisible();
    expect(tapped).toHaveAttribute('aria-busy', 'false');
  });

  it('reads them again once a story opened from them closes', async () => {
    days = { '2026-11-10': [onDay('2026-11-10', 2024)], '2026-11-09': [onDay('2026-11-09', 2023)] };
    renderApp('/');
    fireEvent.click(
      await (await shownTray()).findByRole('link', { name: 'Yesterday, not seen yet' }),
    );
    const story = await screen.findByRole('dialog');
    delete days['2026-11-10'];

    fireEvent.click(await within(story).findByRole('button', { name: 'Close' }));

    await vi.waitFor(() => {
      expect(circles().map((circle) => circle.textContent)).toEqual(['9 Nov']);
    });
    expect(requested).toEqual([firstPage, firstPage]);
  });
});

describe('earlier days', () => {
  const earlier = () => within(tray()).getByRole('button', { name: /Earlier days|Nothing/ });

  async function openLanding() {
    days['2026-11-10'] = [onDay('2026-11-10', 2024)];
    const rendered = renderApp('/');
    await (await shownTray()).findByRole('link', { name: 'Yesterday, not seen yet' });
    return rendered;
  }

  it('is the last item of the tray, and adds the next recent days however far back, from one request', async () => {
    days['2026-11-02'] = [onDay('2026-11-02', 2023)];
    days['2026-09-01'] = [onDay('2026-09-01', 2020)];
    const { container } = await openLanding();
    expect(within(tray()).getAllByRole('listitem').at(-1)).toContainElement(earlier());

    fireEvent.click(earlier());

    expect(await within(tray()).findByRole('link', { name: '1 Sep, not seen yet' })).toBeVisible();
    expect(requested).toEqual([firstPage, later(6)]);
    expect(items()).toEqual(['Yesterday', '2 Nov', '1 Sep', 'Nothing earlier']);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('adds the next recent days with a tap from an address with no earlier pages', async () => {
    days['2026-11-10'] = [onDay('2026-11-10', 2024)];
    days['2026-11-02'] = [onDay('2026-11-02', 2023)];
    renderApp('/?earlier=0');
    await (await shownTray()).findByRole('link', { name: 'Yesterday, not seen yet' });

    fireEvent.click(earlier());

    expect(await within(tray()).findByRole('link', { name: '2 Nov, not seen yet' })).toBeVisible();
    expect(requested).toEqual([firstPage, later(6)]);
  });

  it('asks for six more recent days with each tap', async () => {
    onEachDay('2026-10-', 1, 13, 2020);
    await openLanding();

    fireEvent.click(earlier());
    await within(tray()).findByRole('link', { name: '8 Oct, not seen yet' });
    fireEvent.click(earlier());

    expect(await within(tray()).findByRole('link', { name: '2 Oct, not seen yet' })).toBeVisible();
    expect(requested).toEqual([firstPage, later(6), later(12)]);
    expect(circles()).toHaveLength(13);
    expect(earlier()).toHaveAccessibleName('Earlier days');
  });

  it("goes back as far as the day after today's date a year ago, so no day and month shows twice", async () => {
    for (const date of ['2026-11-01', '2026-01-01', '2025-12-31', '2025-11-12'])
      days[date] = [onDay(date, 2020)];
    for (const date of ['2025-11-11', '2025-11-10']) days[date] = [onDay(date, 2019)];
    await openLanding();

    fireEvent.click(earlier());

    expect(await within(tray()).findByRole('button', { name: 'Nothing earlier' })).toBeVisible();
    expect(items()).toEqual(['Yesterday', '1 Nov', '1 Jan', '31 Dec', '12 Nov', 'Nothing earlier']);
  });

  it.each([
    ['2028-02-29', '2028-02-28', '2028-02-23', '2027-03-01'],
    ['2027-03-01', '2027-02-28', '2027-02-23', '2026-03-02'],
    ['2027-01-01', '2026-12-31', '2026-12-26', '2026-01-02'],
  ])(
    'on %s, goes back as far as the day after a year before',
    async (today, yesterday, before, since) => {
      vi.setSystemTime(new Date(`${today}T08:00`));
      days[yesterday] = [onDay(yesterday, 2020)];
      renderApp('/?earlier=2');
      await (await shownTray()).findByRole('link', { name: 'Yesterday, not seen yet' });

      expect(requested).toContainEqual({ before, since, limit: 6 });
    },
  );

  it('becomes a disabled Nothing earlier that stays when a page comes back short', async () => {
    days['2026-10-18'] = [onDay('2026-10-18', 2023)];
    const { container } = await openLanding();

    fireEvent.click(earlier());

    expect(await within(tray()).findByRole('button', { name: 'Nothing earlier' })).toBe(earlier());
    expect(earlier()).toBeDisabled();
    expect(items()).toEqual(['Yesterday', '18 Oct', 'Nothing earlier']);
    expect(await axeResults(container)).toHaveNoViolations();
    await advance(10_000);
    fireEvent.click(earlier());
    await advance(0);
    expect(earlier()).toHaveAccessibleName('Nothing earlier');
    expect(requested).toEqual([firstPage, later(6)]);
  });

  it('keeps Nothing earlier when a reread finds a day again', async () => {
    days['2026-10-18'] = [onDay('2026-10-18', 2023)];
    const { router } = await openLanding();
    fireEvent.click(earlier());
    await within(tray()).findByRole('button', { name: 'Nothing earlier' });
    onEachDay('2026-09-', 1, 9, 2020);

    void router.options.context.queryClient.invalidateQueries({ queryKey: ['on-this-day'] });

    expect(await within(tray()).findByRole('link', { name: '5 Sep, not seen yet' })).toBeVisible();
    expect(earlier()).toHaveAccessibleName('Nothing earlier');
  });

  it('shows it is loading until the days it added arrive', async () => {
    const held = hold();
    days['2026-10-31'] = [onDay('2026-10-31', 2023)];
    const { container } = await openLanding();
    expect(earlier()).not.toHaveAttribute('data-pending');
    answer = async (window) => {
      if (window.before === firstPage.before) return null;
      await held.until;
      return Response.json({ days: recentDaysOf((date) => days[date] ?? [])(window) });
    };

    fireEvent.click(earlier());

    await waitFor(() => {
      expect(requested).toHaveLength(2);
    });
    expect(earlier()).toHaveAttribute('data-pending', 'true');
    expect(earlier()).toHaveAttribute('aria-disabled', 'true');
    expect(await axeResults(container)).toHaveNoViolations();
    held.release();
    expect(await within(tray()).findByRole('link', { name: '31 Oct, not seen yet' })).toBeVisible();
    expect(earlier()).not.toHaveAttribute('data-pending');
  });

  it('reads Earlier days with its ring until a short page has rendered, then Nothing earlier', async () => {
    const held = hold();
    const thumbnailHeld = holdPicture(thumbnail(id('2026-10-31')));
    days['2026-10-31'] = [onDay('2026-10-31', 2023)];
    const { container } = await openLanding();
    answer = async (window) => {
      if (window.before !== firstPage.before) await held.until;
      return null;
    };

    fireEvent.click(earlier());
    await waitFor(() => {
      expect(requested).toHaveLength(2);
    });

    expect(earlier()).toHaveAccessibleName('Earlier days');
    expect(earlier()).toHaveAttribute('data-pending', 'true');
    held.release();
    await advance(1000);
    expect(circles().map((circle) => circle.textContent)).toEqual(['Yesterday']);
    expect(earlier()).toHaveAccessibleName('Earlier days');
    expect(earlier()).toHaveAttribute('data-pending', 'true');
    expect(await axeResults(container)).toHaveNoViolations();
    thumbnailHeld.load();
    expect(await within(tray()).findByRole('button', { name: 'Nothing earlier' })).toBeDisabled();
    expect(items()).toEqual(['Yesterday', '31 Oct', 'Nothing earlier']);
    expect(earlier()).not.toHaveAttribute('data-pending');
  });

  it('shows the days it had at once on coming back while the next ones load', async () => {
    onEachDay('2026-10-', 1, 13, 2020);
    const { router } = await openLanding();
    fireEvent.click(earlier());
    await within(tray()).findByRole('link', { name: '8 Oct, not seen yet' });
    const next = hold();
    answer = async (window) => {
      if (window.limit === 12) await next.until;
      return null;
    };
    fireEvent.click(earlier());

    await act(() => router.navigate({ to: '/settings' }));
    act(() => {
      router.history.back();
    });

    expect(
      await (await shownTray()).findByRole('link', { name: '8 Oct, not seen yet' }),
    ).toBeVisible();
    expect(earlier()).toHaveAttribute('data-pending', 'true');
    next.release();
    expect(await within(tray()).findByRole('link', { name: '2 Oct, not seen yet' })).toBeVisible();
  });

  it('keeps the days it shows when a later read of them fails', async () => {
    onEachDay('2026-10-', 1, 9, 2020);
    const { router } = await openLanding();
    fireEvent.click(earlier());
    await within(tray()).findByRole('link', { name: '4 Oct, not seen yet' });
    const shown = items();
    answer = () => problemResponse(503, 'service_unavailable');

    act(() => {
      void router.options.context.queryClient.invalidateQueries({ queryKey: ['on-this-day'] });
    });
    await advance(10_000);

    expect(items()).toEqual(shown);
    expect(within(tray()).queryByRole('button', { name: /Try/ })).toBeNull();
  });

  it('keeps the days it added and shows one Try again after them when the next tap fails', async () => {
    onEachDay('2026-10-', 1, 9, 2020);
    const { container } = await openLanding();
    fireEvent.click(earlier());
    await within(tray()).findByRole('link', { name: '4 Oct, not seen yet' });
    answer = (window) => (window.limit === 12 ? problemResponse(500, 'internal_error') : null);

    fireEvent.click(earlier());
    await advance(8000);

    expect(items()).toEqual([
      'Yesterday',
      '9 Oct',
      '8 Oct',
      '7 Oct',
      '6 Oct',
      '5 Oct',
      '4 Oct',
      "Try againCouldn't load",
      'Earlier days',
    ]);
    expect(await axeResults(container)).toHaveNoViolations();

    answer = () => null;
    fireEvent.click(within(tray()).getByRole('button', { name: 'Try loading these days again' }));

    expect(await within(tray()).findByRole('link', { name: '1 Oct, not seen yet' })).toBeVisible();
    expect(within(tray()).queryByRole('button', { name: /Try/ })).toBeNull();
  });

  it('never shows the days it added before the days above them', async () => {
    const thumbnailHeld = holdPicture(thumbnail(id('2026-11-10')));
    days = {
      '2026-11-10': [onDay('2026-11-10', 2024)],
      '2026-10-31': [onDay('2026-10-31', 2023)],
    };
    renderApp('/?earlier=2');
    await vi.waitFor(() => {
      together(firstPage, later(6));
    });
    await advance(1000);

    expect(circles()).toEqual([]);
    expect(tray()).toHaveAttribute('aria-busy', 'true');
    thumbnailHeld.load();
    expect(await within(tray()).findByRole('link', { name: '31 Oct, not seen yet' })).toBeVisible();
    expect(circles().map((circle) => circle.textContent)).toEqual(['Yesterday', '31 Oct']);
  });

  it('keeps the days shown while it adds more whose pictures still load', async () => {
    const thumbnailHeld = holdPicture(thumbnail(id('2026-10-31')));
    days['2026-10-31'] = [onDay('2026-10-31', 2023)];
    await openLanding();

    const button = earlier();
    fireEvent.click(button);
    await advance(1000);

    expect(circles().map((circle) => circle.textContent)).toEqual(['Yesterday']);
    expect(button).toHaveAttribute('data-pending', 'true');
    thumbnailHeld.load();
    expect(await within(tray()).findByRole('link', { name: '31 Oct, not seen yet' })).toBeVisible();
    expect(button).not.toHaveAttribute('data-pending');
  });

  it('shows the next six without waiting again for pictures of the six above it', async () => {
    onEachDay('2026-10-', 1, 13, 2020);
    await openLanding();
    fireEvent.click(earlier());
    await within(tray()).findByRole('link', { name: '8 Oct, not seen yet' });
    const thumbnailHeld = holdPicture(thumbnail(id('2026-10-02')));

    fireEvent.click(earlier());
    await advance(1000);

    expect(circles()).toHaveLength(7);
    thumbnailHeld.load();
    expect(await within(tray()).findByRole('link', { name: '2 Oct, not seen yet' })).toBeVisible();
  });

  describe('once it added more', () => {
    const bar = () => screen.getByRole('navigation', { name: '' });

    async function addedEarlier() {
      onEachDay('2026-10-', 21, 29, 2023);
      const rendered = await openLanding();
      fireEvent.click(earlier());
      await within(tray()).findByRole('link', { name: '24 Oct, not seen yet' });
      return rendered;
    }

    const shownAgain = async () => {
      const shown = await shownTray();
      expect(await shown.findByRole('link', { name: '24 Oct, not seen yet' })).toBeVisible();
      expect(circles()).toHaveLength(7);
      expect(tray()).toHaveAttribute('aria-busy', 'false');
    };

    it('keeps them in the address, without a new entry in history', async () => {
      const { router } = await addedEarlier();

      expect(router.state.location.href).toBe('/?earlier=2');
      expect(router.history.length).toBe(1);
    });

    it('opens with them from the address, one request for each page and one for the rest', async () => {
      onEachDay('2026-10-', 21, 29, 2023);
      days['2026-11-10'] = [onDay('2026-11-10', 2024)];
      renderApp('/?earlier=2');

      await shownAgain();
      together(firstPage, later(6));
    });

    it.each([
      [
        'Today in the bottom bar',
        () => fireEvent.click(within(bar()).getByRole('link', { name: 'Today' })),
      ],
      [
        'Back',
        (router: ReturnType<typeof renderApp>['router']) => {
          router.history.back();
        },
      ],
    ])('still shows them, from what it read, back from Settings through %s', async (_, back) => {
      const { router } = await addedEarlier();
      fireEvent.click(within(bar()).getByRole('link', { name: 'Settings' }));
      await screen.findByRole('heading', { level: 1, name: 'Settings' });
      const answers = hold();
      answer = async () => {
        await answers.until;
        return Response.json({ days: [] });
      };

      act(() => {
        back(router);
      });

      await shownAgain();
      expect(router.state.location.href).toBe('/?earlier=2');
      answers.release();
    });

    it('still shows them behind a story opened from them, and once it closes', async () => {
      const { router } = await addedEarlier();

      fireEvent.click(within(tray()).getByRole('link', { name: '24 Oct, not seen yet' }));
      const story = await screen.findByRole('dialog');
      expect(router.state.location.href).toBe('/day/2026-10-24?year=2023&earlier=2');
      fireEvent.click(await within(story).findByRole('button', { name: 'Close' }));

      await vi.waitFor(() => {
        expect(screen.queryByRole('dialog')).toBeNull();
      });
      await shownAgain();
      expect(router.state.location.href).toBe('/?earlier=2');
    });

    it.each([
      ['0', null],
      ['-1', null],
      ['soon', null],
      ['2.5', null],
      ['Infinity', null],
      ['3', 12],
      ['100000', 360],
    ])('reads an address of earlier=%s as asking for %s more', async (earlierPages, limit) => {
      days['2026-11-10'] = [onDay('2026-11-10', 2024)];
      renderApp(`/?earlier=${earlierPages}`);
      await (await shownTray()).findByRole('link', { name: 'Yesterday, not seen yet' });
      await advance(0);

      if (limit === null) together(firstPage);
      else together(firstPage, later(limit));
    });

    it('keeps them when it becomes visible on the same day', async () => {
      const { router } = await addedEarlier();

      act(() => {
        becomes('hidden');
      });
      act(() => {
        becomes('visible');
      });
      await advance(0);

      await shownAgain();
      expect(router.state.location.href).toBe('/?earlier=2');
    });
  });

  it('starts again from the last six days when it becomes visible on a new day', async () => {
    days['2026-10-31'] = [onDay('2026-10-31', 2023)];
    const { router } = await openLanding();
    fireEvent.click(earlier());
    await within(tray()).findByRole('link', { name: '31 Oct, not seen yet' });

    vi.setSystemTime(new Date(2026, 10, 12, 8));
    act(() => {
      becomes('hidden');
    });
    await advance(1000);
    expect(router.state.location.href).toBe('/?earlier=2');
    act(() => {
      becomes('visible');
    });
    await advance(0);

    await vi.waitFor(() => {
      expect(within(tray()).getByRole('link', { name: '10 Nov, not seen yet' })).toBeVisible();
    });
    expect(items()).toEqual(['10 Nov', 'Earlier days']);
    expect(requested.at(-1)).toEqual({ before: '2026-11-12', since: '2026-11-06', limit: 6 });
    expect(router.state.location.href).toBe('/');
    expect(router.history.length).toBe(1);
  });
});
