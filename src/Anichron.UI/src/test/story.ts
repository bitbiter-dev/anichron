import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { expect, vi } from 'vitest';
import { fakeDisplay } from './display';
import { drag as dragFrom, swipe as swipeFrom } from './drag';
import { refreshSucceeds } from './handlers/auth';
import {
  memory,
  onThisDayAnswers,
  proxyPath,
  proxyUrl,
  todayAnd,
  yearGroup,
} from './handlers/flashbacks';
import { proxyAnswers } from './handlers/proxies';
import { renderApp } from './render-app';
import { server } from './server';
import { advance } from './time';

let waiting: (() => void)[] = [];

export function answerNextPreview() {
  waiting.shift()?.();
}

export const ids = {
  a2025: '0199a1b2-c3d4-7e5f-8a9b-0000000a2025',
  b2025: '0199a1b2-c3d4-7e5f-8a9b-0000000b2025',
  c2025: '0199a1b2-c3d4-7e5f-8a9b-0000000c2025',
  a2023: '0199a1b2-c3d4-7e5f-8a9b-0000000a2023',
  a2021: '0199a1b2-c3d4-7e5f-8a9b-0000000a2021',
  b2021: '0199a1b2-c3d4-7e5f-8a9b-0000000b2021',
};
export const preview = (id: string) => proxyUrl(id, 'preview');
export const thumbnail = (id: string) => proxyUrl(id, 'thumbnail');
export const storyName = 'Flashback from November 11';

type Memories = ReturnType<typeof yearGroup>[];

export const threeYears = (): Memories => [
  yearGroup(2025, memory(ids.a2025, 2025), memory(ids.b2025, 2025)),
  yearGroup(2023, memory(ids.a2023, 2023)),
  yearGroup(2021, memory(ids.a2021, 2021), memory(ids.b2021, 2021)),
];

export const flashback: { years: Memories; requested: string[] } = { years: [], requested: [] };

export const landingName = 'On This Day, 11 Nov, not seen yet';
export const todayCard = () => screen.getByRole('link', { name: landingName });
export const story = () => screen.getByRole('dialog', { name: storyName });
export const button = (name: string) => within(story()).getByRole('button', { name });
export function fromMemory(source: string | null) {
  const kept = source?.match(/^memory:(.*)$/)?.[1];
  if (kept === undefined) throw new Error(`${String(source)} is not shown from memory`);
  return kept;
}
export const showing = () => fromMemory(picture().getAttribute('src'));
export const drag = (x: number, y: number, from: Element = middle(), stepMilliseconds = 16) =>
  dragFrom(x, y, from, stepMilliseconds);
export const swipe = (x: number, y: number, from: Element = middle(), stepMilliseconds = 16) =>
  swipeFrom(x, y, from, stepMilliseconds);

export const landing = 300 + 16;
export const pushLands = () => advance(landing);

export const failure = "Couldn't load this memory";
export const middle = () => button('Previous').nextElementSibling as HTMLElement;
export const track = () => middle().parentElement?.previousElementSibling as HTMLElement;
export const fromStore = 'img[src^="memory:"]';
export const allOnScreen = (selector: string) =>
  [...story().querySelectorAll(selector)].filter((element) => !element.closest('[inert]'));
export const onScreen = (selector: string) => allOnScreen(selector)[0] ?? null;
export const segment = (index: number) => allOnScreen('ol > li > span')[index] as HTMLElement;
export const segmentStates = () =>
  allOnScreen('ol > li > span').map((span) => span.getAttribute('data-state'));
export const circle = () => story().querySelector('[data-circle]');
export const picture = () => onScreen(fromStore) as HTMLImageElement;
export const standIn = () => onScreen('img:not([src^="memory:"])');

export async function shown() {
  await waitFor(() => {
    if (!onScreen(fromStore)) answerNextPreview();
    expect(onScreen(fromStore)).not.toBeNull();
  });
  const image = picture();
  fireEvent.load(image);
  await advance(0);
  return fromMemory(image.getAttribute('src'));
}

export async function openLanding() {
  const rendered = renderApp('/');
  await screen.findByRole('link', { name: landingName });
  return rendered;
}

export const phone = () => fakeDisplay({ jpegXl: true, longEdge: 844 });
export const compact = (id: string) => proxyUrl(id, 'compact-preview');
export const withCompact = (asset: ReturnType<typeof memory>) => ({
  ...asset,
  proxies: { ...asset.proxies, compactPreview: proxyPath(asset.id, 'compact-preview') },
});

export async function openStory(path: string, display = fakeDisplay()) {
  const rendered = renderApp(path, { display });
  await screen.findByRole('dialog', { name: storyName });
  await waitFor(() => {
    expect(picture()).not.toBeNull();
  });
  return rendered;
}

export function serveThreeYears() {
  waiting = [];
  flashback.requested = [];
  flashback.years = threeYears();
  vi.setSystemTime(new Date(2026, 10, 11, 8));
  server.use(
    refreshSucceeds(),
    onThisDayAnswers(
      todayAnd(['2024-11-11', '2026-11-11'], (date) => {
        flashback.requested.push(date);
        return flashback.years;
      }),
    ),
  );
}

export function previewsNotPrefetched() {
  let opened = false;
  server.use(
    proxyAnswers([], (url) => {
      if (!url.includes('/preview?')) return undefined;
      if (!opened) {
        opened = true;
        return undefined;
      }
      return new Promise<undefined>((resolve) => {
        waiting.push(() => {
          resolve(undefined);
        });
      });
    }),
  );
}

export const toast = () => screen.getByRole('alertdialog');

export const clip = (id: string) => proxyUrl(id, 'video');
export const video = () => story().querySelector('video') as HTMLVideoElement;
export const film = (id: string, year: number, overrides: Parameters<typeof memory>[2] = {}) =>
  memory(id, year, {
    mediaType: 'Video',
    durationSeconds: 12,
    proxies: {
      thumbnail: proxyPath(id, 'thumbnail'),
      preview: proxyPath(id, 'preview'),
      compactPreview: null,
      video: proxyPath(id, 'video'),
    },
    ...overrides,
  });

export async function fire(event: 'canPlay' | 'playing' | 'waiting' | 'ended' | 'error') {
  fireEvent[event](video());
  await advance(0);
}
