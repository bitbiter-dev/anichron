import { useMatch, useRouter } from '@tanstack/react-router';
import { useCallback, useMemo, useState, useSyncExternalStore } from 'react';
import { useFocusRing } from 'react-aria';
import { useTranslation } from 'react-i18next';
import type { YearGroup } from '../../api/flashbacks';
import { isVisible, onVisibilityChange } from '../../shared/listen';
import { reducesMotion } from '../../shared/reduced-motion';
import { dayLabel, memoryDate, type MemoryDay, seenName } from './day';
import { type CardPicture, cardThumbnails } from './day-view';
import { keptArrivals } from './today-card';
import { createTurning } from './turning';
import { useOpening, useTap } from './use-opening';

export function useTodayCard(
  date: string,
  years: readonly YearGroup[],
  seen: boolean,
  firstScreenShown: boolean,
) {
  const { t } = useTranslation();
  const { downloads } = useRouter().options.context.api.media;
  const [{ first, others, days }] = useState(() => {
    const [first, ...rest] = cardThumbnails(years) as [CardPicture, ...CardPicture[]];
    const kept = rest.filter((picture): picture is CardPicture<string> => picture.url !== null);
    return {
      first: first.url,
      others: kept.map(({ url }) => url),
      days: [first, ...kept].map(({ day }) => day),
    };
  });
  const [turning] = useState(() => createTurning(others, downloads));
  const [claim] = useState(() => downloads.claim('background'));
  const leaf =
    useMatch({ from: '/signed-in/shell/on-this-day/', shouldThrow: false }) !== undefined;
  const ring = useFocusRing();
  const visible = useSyncExternalStore(onVisibilityChange, isVisible);
  const newest = years[0] as YearGroup;
  const opening = useOpening(date, newest.year);
  const still = !leaf || opening || ring.isFocusVisible || !visible || reducesMotion();
  const turns = useCallback(
    (listener: () => void) => turning.subscribe(still, listener),
    [turning, still],
  );
  const shown = useSyncExternalStore(turns, turning.shown);
  const arrivals = useMemo(
    () => keptArrivals(downloads, claim, others, firstScreenShown),
    [downloads, claim, others, firstScreenShown],
  );
  const { sourceOf } = useSyncExternalStore(arrivals, downloads.snapshot);
  const sources = [first, ...others.map(sourceOf)];
  return {
    label: seenName(
      t,
      t('onThisDay.cardName', {
        title: t('onThisDay.title'),
        day: dayLabel(t, date, 'onThisDay.today'),
      }),
      seen,
    ),
    newestYear: newest.year,
    opening,
    tap: useTap(date, newest.year, sources[shown] as string | null),
    focusProps: ring.focusProps,
    pictures: sources.map((source, place) => ({
      key: place,
      source,
      date: memoryDate(t, date, days[place] as MemoryDay),
      shown: place === shown || undefined,
    })),
  };
}
