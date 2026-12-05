import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../../test/axe';
import { refreshSucceeds } from '../../test/handlers/auth';
import {
  memory,
  onThisDayAnswers,
  recentDaysAnswers,
  recentDaysOf,
  yearGroup,
} from '../../test/handlers/flashbacks';
import { renderApp } from '../../test/render-app';
import { server } from '../../test/server';
import { advance } from '../../test/time';

const id = (date: string, n = 0) =>
  `0199a1b2-c3d4-7e5f-8a9b-${String(n)}000${date.replaceAll('-', '')}`;
const onDay = (date: string, year: number) =>
  yearGroup(year, memory(id(date), year), memory(id(date, 1), year));

const growMilliseconds = 400;
const memoryMilliseconds = 5000;

let days: Record<string, ReturnType<typeof yearGroup>[]>;

const story = () => screen.getByRole('dialog');
const close = () => within(story()).getByRole('button', { name: 'Close' });
const shownPicture = () => story().querySelector('img[src^="memory:"]') as HTMLImageElement;
const segment = (index: number) => story().querySelectorAll('ol > li > span')[index];
const todayCard = () => screen.findByRole('link', { name: '11 Nov' });

function thumbnailsAt(box: { x: number; y: number; width: number; height: number }) {
  vi.spyOn(Element.prototype, 'getBoundingClientRect').mockReturnValue(DOMRect.fromRect(box));
}

async function opened() {
  const dialog = await screen.findByRole('dialog');
  await waitFor(() => {
    expect(shownPicture()).not.toBeNull();
  });
  fireEvent.load(shownPicture());
  await advance(0);
  return dialog;
}

async function landed() {
  for (let waited = 0; close().closest('[style*="opacity: 0"]'); waited++) {
    if (waited > growMilliseconds) throw new Error('The story never landed.');
    await advance(1);
  }
}

beforeEach(() => {
  days = { '2026-11-11': [onDay('2026-11-11', 2025)], '2026-11-10': [onDay('2026-11-10', 2024)] };
  vi.setSystemTime(new Date(2026, 10, 11, 8));
  server.use(
    refreshSucceeds(),
    onThisDayAnswers((date) => days[date] ?? []),
    recentDaysAnswers(recentDaysOf((date) => days[date] ?? [])),
  );
});

describe('a story opened by a tap', () => {
  it('shows only its picture while it grows, then its controls once it lands', async () => {
    renderApp('/');
    const card = await todayCard();
    thumbnailsAt({ x: 16, y: 100, width: 160, height: 213 });

    fireEvent.click(card);
    await opened();

    expect(close()).not.toBeVisible();
    expect(within(story()).getByText('1 year ago, today')).not.toBeVisible();
    await advance(growMilliseconds);
    expect(close()).toBeVisible();
    expect(within(story()).getByText('1 year ago, today')).toBeVisible();
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it("starts its first memory's time once it lands", async () => {
    renderApp('/');
    const card = await todayCard();
    thumbnailsAt({ x: 16, y: 100, width: 160, height: 213 });

    fireEvent.click(card);
    await opened();
    await landed();
    await advance(memoryMilliseconds - 1);
    expect(segment(0)).toHaveAttribute('data-state', 'playing');

    await advance(1);
    expect(segment(1)).toHaveAttribute('data-state', 'playing');
  });
});
