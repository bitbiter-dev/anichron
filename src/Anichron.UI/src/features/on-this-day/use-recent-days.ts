import { useQuery } from '@tanstack/react-query';
import { getRouteApi, useRouter } from '@tanstack/react-router';
import type { ParseKeys, TFunction } from 'i18next';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { RecentDay as Summary } from '../../api/flashbacks';
import {
  dayAfterAYearBefore,
  dayLabel,
  daysBefore,
  daysPerPage,
  recentDaysQuery,
  seenName,
} from './day';
import { useGroupsShown } from './use-groups-shown';
import { failedToLoad } from '../../shared/failure';

export interface DayWithMemories {
  date: string;
  name: string;
  seen: boolean;
  label: string;
  newestYear: number;
  thumbnail: string | null;
  blurhash: string | null;
}

export interface FailedPage {
  page: number;
  retry: () => void;
}

export type RecentDay = DayWithMemories | FailedPage;

export function hasMemories(day: RecentDay): day is DayWithMemories {
  return 'newestYear' in day;
}

function label(t: TFunction, today: string, date: string) {
  return date === daysBefore(today, 1) ? t('onThisDay.yesterday') : dayLabel(t, date);
}

function thumbnails(days: readonly Summary[]) {
  return days.map(({ memory }) => memory.proxies.thumbnail);
}

function earlierLabel(exhausted: boolean): ParseKeys {
  return exhausted ? 'onThisDay.nothingEarlier' : 'onThisDay.earlier';
}

export function useRecentDays(today: string) {
  const { t } = useTranslation();
  const { api } = useRouter().options.context;
  const home = getRouteApi('/signed-in/shell/on-this-day');
  const { earlier: pages = 1 } = home.useSearch();
  const navigate = home.useNavigate();
  const before = daysBefore(today, daysPerPage);
  const since = dayAfterAYearBefore(today);
  const limit = (pages - 1) * daysPerPage;
  const first = useQuery(
    recentDaysQuery(api, { before: today, since: before, limit: daysPerPage }),
  );
  const later = useQuery({ ...recentDaysQuery(api, { before, since, limit }), enabled: pages > 1 });
  const previous = useQuery({
    ...recentDaysQuery(api, { before, since, limit: limit - daysPerPage }),
    enabled: false,
  });
  const laterDays = later.data ?? previous.data ?? [];
  const [exhausted, setExhausted] = useState(false);
  const shownPages = useGroupsShown([
    { settled: !first.isPending, pictures: thumbnails(first.data ?? []) },
    ...Array.from({ length: pages - 1 }, (_, page) => {
      const onPage = laterDays.slice(page * daysPerPage, (page + 1) * daysPerPage);
      return {
        settled: !later.isPending || onPage.length === daysPerPage,
        pictures: thumbnails(onPage),
      };
    }),
  ]);
  if (!exhausted && shownPages === pages && later.data && later.data.length < limit)
    setExhausted(true);
  const toDay = ({ date, year, memory, seen }: Summary): DayWithMemories => {
    const shown = label(t, today, date);
    return {
      date,
      name: seenName(t, shown, seen),
      seen,
      label: shown,
      newestYear: year,
      thumbnail: memory.proxies.thumbnail,
      blurhash: memory.blurhash,
    };
  };
  const failed = (page: number, retry: () => unknown): FailedPage[] => [
    { page, retry: () => void retry() },
  ];
  const firstDays: RecentDay[] = failedToLoad(first)
    ? failed(1, first.refetch)
    : (first.data ?? []).map(toDay);
  const shownLater = laterDays.slice(0, Math.max(0, shownPages - 1) * daysPerPage).map(toDay);
  const laterFailed = failedToLoad(later);
  const days = [...firstDays, ...shownLater, ...(laterFailed ? failed(2, later.refetch) : [])];
  const loading = shownPages === 0;
  return {
    days: loading ? [] : days,
    loading,
    empty: !loading && days.length === 0,
    earlierLabel: earlierLabel(exhausted),
    exhausted,
    loadingEarlier: !loading && shownPages < pages,
    showEarlier: () => {
      void navigate({
        to: '/',
        search: (current) => ({ ...current, earlier: pages + 1 }),
        replace: true,
        resetScroll: false,
      });
    },
  } as const;
}

export type Tray = ReturnType<typeof useRecentDays>;
