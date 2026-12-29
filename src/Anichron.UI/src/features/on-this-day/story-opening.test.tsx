import { fireEvent, screen, within, waitFor } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { act } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { problemResponse } from '../../test/handlers/auth';
import { memory, onThisDayAnswers, proxyPath, yearGroup } from '../../test/handlers/flashbacks';
import { holdProxy, proxyAnswers, stalledProxy } from '../../test/handlers/proxies';
import { fakeDisplay } from '../../test/display';
import { renderApp } from '../../test/render-app';
import { server } from '../../test/server';
import { advance } from '../../test/time';
import { askedPictures, holdPicture } from '../../test/pictures';
import {
  ids,
  preview,
  thumbnail,
  storyName,
  threeYears,
  flashback,
  todayCard,
  story,
  button,
  showing,
  failure,
  onScreen,
  segment,
  picture,
  standIn,
  shown,
  openLanding,
  phone,
  compact,
  withCompact,
  openStory,
  serveThreeYears,
} from '../../test/story';

beforeEach(serveThreeYears);

describe('opening a story', () => {
  it('opens a dialog at the newest year group', async () => {
    const { router, container } = await openLanding();

    fireEvent.click(todayCard());

    expect(await screen.findByRole('dialog', { name: storyName })).toBeVisible();
    expect(router.state.location.href).toBe('/day/2026-11-11?year=2025');
    expect(await shown()).toBe(preview(ids.a2025));
    expect(within(story()).getByText('1 year ago, today')).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  function holdFirstPreview(received: string[] = [], id = ids.a2025) {
    const { handler, release } = holdProxy(preview(id), received);
    server.use(handler);
    return release;
  }

  it('keeps the tapped year busy until its first picture is loaded when its thumbnail was not decoded', async () => {
    const received: string[] = [];
    const answerFirst = holdFirstPreview(received);
    holdPicture(thumbnail(ids.a2025)).fail();
    await openLanding();
    const tapped = todayCard();

    fireEvent.click(tapped);
    await waitFor(() => {
      expect(received).toContain(preview(ids.a2025));
    });
    await advance(5000);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(todayCard()).toHaveAttribute('aria-busy', 'true');
    expect(received).not.toContain(preview(ids.b2025));
    answerFirst();
    expect(await screen.findByRole('dialog', { name: storyName })).toBeVisible();
    expect(showing()).toBe(preview(ids.a2025));
  });

  it('opens at once on the thumbnail the landing screen showed, then on its picture', async () => {
    const answerFirst = holdFirstPreview();
    const { container } = await openLanding();

    fireEvent.click(todayCard());

    expect(await screen.findByRole('dialog', { name: storyName })).toBeVisible();
    expect(standIn()).toHaveAttribute('src', thumbnail(ids.a2025));
    expect(picture()).toBeNull();
    await advance(5000);
    expect(segment(0).getAttribute('data-state')).toBe('playing');
    expect(segment(0).style.animationPlayState).toBe('paused');
    expect(await axeResults(container)).toHaveNoViolations();

    answerFirst();
    await waitFor(() => {
      expect(picture()).not.toBeNull();
    });
    expect(standIn()).toHaveAttribute('src', thumbnail(ids.a2025));
    fireEvent.load(picture());
    await advance(0);

    expect(showing()).toBe(preview(ids.a2025));
    expect(standIn()).toBeNull();
    expect(segment(0).style.animationPlayState).toBe('running');
  });

  it('shows a thumbnail decoded while its picture loads from the next step of the story', async () => {
    const decoding = holdPicture(thumbnail(ids.a2025));
    await openStory('/day/2026-11-11?year=2025');
    await waitFor(() => {
      expect(askedPictures()).toContain(thumbnail(ids.a2025));
    });
    expect(standIn()).toBeNull();

    decoding.load();
    await advance(0);
    fireEvent.click(button('Pause'));
    await advance(0);

    expect(standIn()).toHaveAttribute('src', thumbnail(ids.a2025));
  });

  it("asks for the next memory's picture once Next is tapped before the first picture arrives", async () => {
    const received: string[] = [];
    server.use(stalledProxy(preview(ids.a2025), [], received));
    await openLanding();
    fireEvent.click(todayCard());
    await screen.findByRole('dialog', { name: storyName });
    await advance(0);
    expect(received).not.toContain(preview(ids.b2025));

    fireEvent.click(button('Next'));
    await advance(0);

    expect(received).toContain(preview(ids.b2025));
    fireEvent.click(button('Close'));
    await advance(0);
  });

  it('drops the thumbnail when its picture cannot be loaded, and says so', async () => {
    const answerFirst = holdFirstPreview();
    await openLanding();
    fireEvent.click(todayCard());
    await screen.findByRole('dialog', { name: storyName });
    expect(standIn()).not.toBeNull();

    await advance(10_000);

    expect(within(story()).getByText(failure)).toBeVisible();
    expect(onScreen('img')).toBeNull();
    answerFirst();
  });

  it('keeps a tapped video busy until its preview is loaded, and opens on no thumbnail', async () => {
    flashback.years = [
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
    const answerFirst = holdFirstPreview([], ids.a2023);
    await openLanding();

    fireEvent.click(todayCard());
    await advance(5000);

    expect(screen.queryByRole('dialog')).toBeNull();
    answerFirst();
    expect(await screen.findByRole('dialog', { name: storyName })).toBeVisible();
    expect(onScreen('img')).toBeNull();
  });

  it('loads the first picture only on opening, not again when the session renews', async () => {
    const received: string[] = [];
    server.use(proxyAnswers(received));
    await openLanding();
    fireEvent.click(todayCard());
    await screen.findByRole('dialog', { name: storyName });

    await advance(900_000);

    expect(received.filter((url) => url === preview(ids.a2023))).toHaveLength(1);
  });

  it('opens at once on a first memory without a picture, asking for none', async () => {
    flashback.years = [
      yearGroup(
        2023,
        memory(ids.a2023, 2023, {
          proxies: { thumbnail: null, preview: null, compactPreview: null, video: null },
        }),
      ),
    ];
    const urls: string[] = [];
    const record = ({ request }: { request: Request }) => {
      urls.push(new URL(request.url).pathname);
    };
    server.events.on('request:start', record);
    await openLanding();

    fireEvent.click(todayCard());

    expect(await screen.findByRole('dialog', { name: storyName })).toBeVisible();
    server.events.removeListener('request:start', record);
    expect(urls.filter((path) => !path.startsWith('/api/'))).toEqual([]);
  });

  it('opens when the first picture cannot be loaded', async () => {
    server.use(
      proxyAnswers([], (url) =>
        url === preview(ids.a2023) ? new HttpResponse(null, { status: 404 }) : undefined,
      ),
    );
    await openLanding();

    fireEvent.click(todayCard());

    expect(await screen.findByRole('dialog', { name: storyName })).toBeVisible();
  });

  it('stays open on a first picture it moved past, not loading it again, when the session renews', async () => {
    const received: string[] = [];
    server.use(stalledProxy(preview(ids.a2025), [], received));
    await openLanding();
    fireEvent.click(todayCard());
    await screen.findByRole('dialog', { name: storyName });
    fireEvent.click(button('Next'));
    fireEvent.click(button('Next'));
    await advance(0);

    await advance(900_000);

    expect(screen.getByRole('dialog', { name: storyName })).toBeVisible();
    expect(received.filter((url) => url === preview(ids.a2025))).toHaveLength(1);
  });

  it('opens a reload at the year group in the address, from its first memory', async () => {
    await openStory('/day/2026-11-11?year=2021');

    expect(showing()).toBe(preview(ids.a2021));
    expect(within(story()).getByText('5 years ago, today')).toBeVisible();
  });

  it.each(['/day/2026-11-11?year=2024', '/day/2026-11-11?year=soon', '/day/2026-11-11'])(
    'opens %s at the first year group',
    async (path) => {
      await openStory(path);

      expect(showing()).toBe(preview(ids.a2025));
    },
  );

  it('counts the years from the day of the story', async () => {
    renderApp('/day/2024-11-11?year=2023');

    expect(await screen.findByRole('dialog', { name: 'Flashback from November 11' })).toBeVisible();
    expect(await screen.findByText('1 year ago (2023)')).toBeVisible();
    expect(flashback.requested).toContain('2024-11-11');
  });

  it.each(['/no-such-page', '/day/2026-02-30?year=2023', '/day/2026-1-1', '/day/nonsense'])(
    'treats %s as an unknown page',
    async (path) => {
      const { container } = renderApp(path);

      expect(
        await screen.findByRole('heading', { level: 1, name: 'Page not found' }),
      ).toBeVisible();
      expect(screen.queryByRole('link', { name: 'Today' })).toBeNull();
      expect(screen.queryByRole('dialog')).toBeNull();
      expect(await axeResults(container)).toHaveNoViolations();
    },
  );

  it('says so when the day cannot be loaded, and Try again plays it', async () => {
    let failing = true;
    server.use(
      onThisDayAnswers(() =>
        failing ? problemResponse(503, 'service_unavailable') : threeYears(),
      ),
    );
    const { container } = renderApp('/day/2026-11-11?year=2023');
    await screen.findByRole('dialog', { name: storyName });
    await advance(10_000);

    expect(within(story()).getByText("Can't reach Anichron. Check your connection.")).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();

    failing = false;
    fireEvent.click(within(story()).getByRole('button', { name: 'Try again' }));
    await advance(0);
    expect(await shown()).toBe(preview(ids.a2023));
  });

  it('closes at once on a day already loaded without memories', async () => {
    flashback.years = [];
    const { router } = renderApp('/');
    await screen.findByText('Nothing from this day in earlier years');

    await act(() => router.navigate({ href: '/day/2026-11-11?year=2023' }));

    expect(await screen.findByText('Nothing from this day in earlier years')).toBeVisible();
    expect(router.state.location.href).toBe('/');
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('closes at once on a day without memories', async () => {
    flashback.years = [];
    const { router } = renderApp('/day/2026-11-11?year=2023');

    expect(await screen.findByText('Nothing from this day in earlier years')).toBeVisible();
    expect(router.state.location.href).toBe('/');
    expect(screen.queryByRole('dialog')).toBeNull();
  });
});

describe('closing a story', () => {
  it.each([
    [
      'the close button',
      () => {
        fireEvent.click(screen.getByRole('button', { name: 'Close' }));
      },
    ],
    [
      'Escape',
      () => {
        fireEvent.keyDown(story(), { key: 'Escape' });
      },
    ],
  ])('with %s goes back to the landing screen', async (_, close) => {
    const { router } = await openLanding();
    fireEvent.click(todayCard());
    await screen.findByRole('dialog', { name: storyName });

    close();
    await advance(0);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(router.state.location.href).toBe('/');
    expect(router.history.canGoBack()).toBe(false);
  });

  it('stops playing once closed, so it fetches nothing more ahead', async () => {
    const received: string[] = [];
    server.use(proxyAnswers(received));
    await openStory('/day/2026-11-11?year=2025');
    await shown();
    fireEvent.click(button('Close'));
    await advance(0);
    expect(screen.queryByRole('dialog', { name: storyName })).toBeNull();

    await advance(60_000);

    expect(received).not.toContain(preview(ids.a2021));
  });

  it('fetches nothing more ahead once closed over a landing without a card', async () => {
    server.use(onThisDayAnswers((date) => (date === '2024-11-11' ? threeYears() : [])));
    const received: string[] = [];
    const { handler, release } = holdProxy(preview(ids.b2025), received);
    server.use(handler);
    renderApp('/day/2024-11-11?year=2025');
    await screen.findByRole('dialog', { name: 'Flashback from November 11' });
    await waitFor(() => {
      expect(received).toContain(preview(ids.b2025));
    });

    fireEvent.click(screen.getByRole('button', { name: 'Close' }));
    await advance(0);
    release();
    await advance(60_000);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(received).not.toContain(preview(ids.a2023));
  });

  it("with the browser's back button closes it", async () => {
    const { router } = await openLanding();
    fireEvent.click(todayCard());
    await screen.findByRole('dialog', { name: storyName });

    act(() => {
      router.history.back();
    });
    await advance(0);

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(router.state.location.href).toBe('/');
  });

  it('reloads the day for the landing screen', async () => {
    await openLanding();
    fireEvent.click(todayCard());
    await screen.findByRole('dialog', { name: storyName });
    flashback.years = [yearGroup(2023, memory(ids.a2023, 2023))];
    expect(flashback.requested).toEqual(['2026-11-11']);

    fireEvent.click(screen.getByRole('button', { name: 'Close' }));

    await advance(0);
    expect(flashback.requested).toEqual(['2026-11-11', '2026-11-11']);
    await waitFor(() => {
      expect(todayCard().querySelector('img')).toHaveAttribute('src', thumbnail(ids.a2023));
    });
  });

  it('stops its clock', async () => {
    const { router } = await openStory('/day/2026-11-11?year=2021');
    await shown();
    await advance(5000);
    await shown();

    fireEvent.click(screen.getByRole('button', { name: 'Close' }));
    await advance(0);
    const closed = router.history.location.state.__TSR_key;
    await advance(5000);

    expect(router.history.location.state.__TSR_key).toBe(closed);
  });

  it('reloads only its own day', async () => {
    renderApp('/day/2024-11-11?year=2023');
    await screen.findByRole('dialog', { name: 'Flashback from November 11' });
    await waitFor(() => {
      expect(flashback.requested.toSorted()).toEqual(['2024-11-11', '2026-11-11']);
    });

    fireEvent.click(screen.getByRole('button', { name: 'Close' }));
    await advance(1000);

    expect(flashback.requested.filter((date) => date === '2026-11-11')).toHaveLength(1);
  });

  it('leaves the landing screen scrolled where it was', async () => {
    await openLanding();
    const tray = screen.getByRole('list', { name: 'Recent days' });
    tray.scrollLeft = 120;
    Object.defineProperty(window, 'scrollY', { value: 300, configurable: true });
    fireEvent.scroll(document);
    const scrollTo = vi.spyOn(window, 'scrollTo');

    fireEvent.click(todayCard());
    await screen.findByRole('dialog', { name: storyName });
    expect(scrollTo).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole('button', { name: 'Close' }));
    await advance(0);

    expect(screen.getByRole('list', { name: 'Recent days' })).toBe(tray);
    expect(tray.scrollLeft).toBe(120);
    expect(scrollTo).toHaveBeenLastCalledWith(expect.objectContaining({ top: 300 }));
  });
});

describe('on a phone', () => {
  it('shows and fetches ahead the compact preview of each memory that has one', async () => {
    const received: string[] = [];
    server.use(proxyAnswers(received));
    flashback.years = [
      yearGroup(2025, withCompact(memory(ids.a2025, 2025)), memory(ids.b2025, 2025)),
    ];

    await openStory('/day/2026-11-11?year=2025', phone());

    expect(await shown()).toBe(compact(ids.a2025));
    await waitFor(() => {
      expect(received).toContain(preview(ids.b2025));
    });
    expect(received).not.toContain(preview(ids.a2025));
  });

  it('shows the preview on a phone that cannot decode JPEG XL', async () => {
    flashback.years = [yearGroup(2025, withCompact(memory(ids.a2025, 2025)))];

    await openStory('/day/2026-11-11?year=2025', fakeDisplay({ jpegXl: false, longEdge: 844 }));

    expect(await shown()).toBe(preview(ids.a2025));
  });
});
