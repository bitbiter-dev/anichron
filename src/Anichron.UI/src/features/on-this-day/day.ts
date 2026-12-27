import type { TFunction } from 'i18next';
import { redirect } from '@tanstack/react-router';
import { mutationOptions, queryOptions, type QueryClient } from '@tanstack/react-query';
import type { Change } from '../../api/assets';
import type { ApiClient } from '../../api/client';
import { mostRecentDays } from '../../api/generated/limits';
import type { Day, RecentDay, RecentWindow, YearGroup } from '../../api/flashbacks';
import type { Memory } from '../../api/memories';
import type { User } from '../../api/session';
import { kindOf, memoryKind, type Load } from '../../shared/memory-kinds';
import { burstsKey, daysKey } from '../../shared/memory-queries';
import { guidOf, integerOf } from '../../shared/search';
import { shownNow } from './shown-memory';

function twoDigits(value: number) {
  return String(value).padStart(2, '0');
}

export function localDate(now = new Date()) {
  return `${String(now.getFullYear())}-${twoDigits(now.getMonth() + 1)}-${twoDigits(now.getDate())}`;
}

export function utcDay(date: string) {
  return new Date(`${date}T00:00:00Z`);
}

export function dayTitleFormat() {
  return { date: { month: 'long', day: 'numeric', timeZone: 'UTC' } } as const;
}

export function storyTitle(t: TFunction, date: string) {
  return t('story.title', { date: utcDay(date), formatParams: dayTitleFormat() });
}

export function daysBefore(date: string, count: number) {
  const day = utcDay(date);
  day.setUTCDate(day.getUTCDate() - count);
  return day.toISOString().slice(0, 10);
}

function inUtc(options: Intl.DateTimeFormatOptions) {
  return { ...options, timeZone: 'UTC' };
}

export function dayLabel(t: TFunction, date: string) {
  const day = utcDay(date);
  return t('onThisDay.day', {
    dayOf: day,
    monthOf: day,
    formatParams: {
      dayOf: inUtc({ day: 'numeric' }),
      monthOf: inUtc({ month: 'short' }),
    },
  });
}

export interface MemoryDay {
  year: number;
  month: number;
  day: number;
}

function memoryDate(t: TFunction, { year, month, day }: MemoryDay) {
  return t('onThisDay.memoryDate', {
    date: new Date(Date.UTC(year, month - 1, day)),
    formatParams: { date: inUtc({ day: 'numeric', month: 'short', year: 'numeric' }) },
  });
}

export function pictureLabel(t: TFunction, today: string, taken: MemoryDay) {
  const { year, month, day } = taken;
  return today.endsWith(`-${twoDigits(month)}-${twoDigits(day)}`)
    ? t('onThisDay.pictureLabel', { year })
    : memoryDate(t, taken);
}

export function seenName(t: TFunction, day: string, seen: boolean) {
  return t(seen ? 'onThisDay.seenDay' : 'onThisDay.unseenDay', { day });
}

export function dayAfterAYearBefore(date: string) {
  const year = String(Number(date.slice(0, 4)) - 1);
  const sameDay = `${year}${date.slice(4)}`;
  return isCalendarDate(sameDay) ? daysBefore(sameDay, -1) : `${year}-03-01`;
}

export function hasPhotos(user: User) {
  return user.hasStorageConfig;
}

export function isCalendarDate(text: string) {
  const date = utcDay(text);
  return !Number.isNaN(date.getTime()) && date.toISOString().slice(0, 10) === text;
}

export function yearsAgo(date: string, year: number) {
  return {
    count: Number(date.slice(0, 4)) - year,
    year,
  };
}

export function dayKey(date: string) {
  return [...daysKey(), date] as const;
}

export function recentDaysKey() {
  return [...daysKey(), 'recent'] as const;
}

export function recentDaysQuery(api: ApiClient, window: RecentWindow) {
  return queryOptions({
    queryKey: [...recentDaysKey(), window],
    queryFn: ({ signal }) => api.flashbacks.recentDays(window, signal),
  });
}

export function dayQuery(api: ApiClient, date: string) {
  return queryOptions({
    queryKey: dayKey(date),
    queryFn: ({ signal }) => api.flashbacks.onThisDay(date, signal),
  });
}

export function pictureQuery(api: ApiClient, url: string) {
  return queryOptions({
    queryKey: [url],
    queryFn: () => api.media.loadImage(url),
    staleTime: Infinity,
    gcTime: Infinity,
  });
}

export interface Interaction {
  id: string;
  change: Change;
}

function reverse(change: Change): Change {
  return Object.fromEntries(Object.entries(change).map(([flag, on]) => [flag, !on]));
}

function apply(queryClient: QueryClient, date: string, { id, change }: Interaction) {
  const changed = (memory: Memory) =>
    memory.id === id ? { ...memory, interaction: { ...memory.interaction, ...change } } : memory;
  const day = queryClient.getQueryData<Day>(dayKey(date)) as Day;
  queryClient.setQueryData<Day>(dayKey(date), {
    ...day,
    years: day.years.map((group) => ({ ...group, memories: group.memories.map(changed) })),
  });
  queryClient.setQueriesData<Memory[]>({ queryKey: burstsKey() }, (frames) => frames?.map(changed));
}

export function interactionMutation(api: ApiClient, queryClient: QueryClient, date: string) {
  return mutationOptions({
    mutationFn: ({ id, change }: Interaction) => api.assets.interact(id, change),
    onMutate: async (interaction) => {
      await queryClient.cancelQueries({ queryKey: dayKey(date) });
      apply(queryClient, date, interaction);
    },
    onError: (_, { id, change }) => {
      apply(queryClient, date, { id, change: reverse(change) });
    },
    onSettled: () => {
      if (queryClient.isMutating() === 1)
        void queryClient.invalidateQueries({ queryKey: dayKey(date) });
    },
  });
}

function markSeen(queryClient: QueryClient, date: string) {
  queryClient.setQueryData<Day>(dayKey(date), (day) => day && { ...day, seen: true });
  queryClient.setQueriesData<RecentDay[]>({ queryKey: recentDaysKey() }, (days) =>
    days?.map((day) => (day.date === date ? { ...day, seen: true } : day)),
  );
}

export function seenMutation(api: ApiClient, queryClient: QueryClient, date: string) {
  return mutationOptions({
    mutationFn: () => api.flashbacks.markSeen(date),
    onMutate: () => {
      markSeen(queryClient, date);
    },
  });
}

export function interactionOf(day: Day, memory: Memory) {
  return (
    day.years.flatMap((group) => group.memories).find(({ id }) => id === memory.id)?.interaction ??
    memory.interaction
  );
}

export function startGroup(years: readonly YearGroup[], year: number | undefined) {
  return Math.max(
    0,
    years.findIndex((group) => group.year === year),
  );
}

export async function loadStory(
  api: ApiClient,
  queryClient: QueryClient,
  date: string,
  year: number,
) {
  const day = queryClient.getQueryData<Day>(dayKey(date));
  const memory = day
    ? day.years[startGroup(day.years, year)]?.memories[0]
    : recentMemoryOf(queryClient, date);
  const cover = memory && shownNow(api, queryClient, memory).cover;
  const first = cover?.proxies.preview;
  if (!first) return;
  const download = api.media.downloads.picture(first);
  if (!standInOf(api, queryClient, cover, { load: 'loading' })) await download;
}

function recentMemoryOf(queryClient: QueryClient, date: string) {
  // Stryker disable next-line ObjectLiteral
  const recentDays = { queryKey: recentDaysKey() };
  return queryClient
    .getQueriesData<RecentDay[]>(recentDays)
    .flatMap(([, days]) => days)
    .find((day) => day?.date === date)?.memory;
}

function pictureDecoded(api: ApiClient, queryClient: QueryClient, url: string | null) {
  // Stryker disable next-line StringLiteral
  return queryClient.getQueryData(pictureQuery(api, url ?? '').queryKey) === true;
}

export function standInOf(
  api: ApiClient,
  queryClient: QueryClient,
  cover: Memory,
  { load }: { load: Load },
) {
  const { thumbnail } = cover.proxies;
  const loadsPicture = load === 'loading' && memoryKind(kindOf(cover)).image(load) === 'picture';
  return loadsPicture && pictureDecoded(api, queryClient, thumbnail) ? thumbnail : null;
}

export const daysPerPage = 6;
const mostPages = Math.floor(mostRecentDays / daysPerPage);

export function homeSearch(search: Record<string, unknown>): { earlier?: number } {
  const earlier = Math.min(integerOf(search.earlier), mostPages);
  return { earlier: earlier > 0 ? earlier : undefined };
}

export function dropFrames({ year, burst }: ReturnType<typeof storySearch>) {
  if (burst) throw redirect({ search: { year } });
}

export function storySearch(search: Record<string, unknown>): { year: number; burst?: string } {
  const burst = guidOf(search.burst);
  return burst ? { year: integerOf(search.year), burst } : { year: integerOf(search.year) };
}
