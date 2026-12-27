import type { UseQueryResult } from '@tanstack/react-query';
import type { ParseKeys } from 'i18next';
import type { Day, YearGroup } from '../../api/flashbacks';
import type { Memory } from '../../api/memories';
import { loadFailure } from '../../shared/failure';

export interface DayView {
  years?: YearGroup[];
  seen?: boolean;
  empty?: true;
  failure?: ParseKeys;
}

export function dayView({ data, error }: UseQueryResult<Day>): DayView {
  if (data) return data.years.length > 0 ? { years: data.years, seen: data.seen } : { empty: true };
  const failure = loadFailure(error, 'onThisDay.failed');
  return failure ? { failure } : {};
}

export function thumbnailOf(group: YearGroup) {
  return (group.memories[0] as Memory).proxies.thumbnail;
}

export interface CardPicture<Url = string | null> {
  url: Url;
  blurhash: string | null;
  year: number;
}

export function cardThumbnails(years: readonly YearGroup[]): CardPicture[] {
  return years.flatMap(({ year, memories }) =>
    memories.map(({ proxies, blurhash }) => ({
      url: proxies.thumbnail,
      blurhash,
      year,
    })),
  );
}

export function cardKey(years: readonly YearGroup[]) {
  return String(cardThumbnails(years).map(({ url }) => url));
}
