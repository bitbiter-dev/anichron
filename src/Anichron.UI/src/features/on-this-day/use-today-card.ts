import { useMatch, useRouter } from '@tanstack/react-router';
import { useCallback, useMemo, useState, useSyncExternalStore } from 'react';
import { useFocusRing } from 'react-aria';
import { useTranslation } from 'react-i18next';
import type { YearGroup } from '../../api/flashbacks';
import { isVisible, onVisibilityChange } from '../../shared/listen';
import { reducesMotion } from '../../shared/reduced-motion';
import { dayLabel, seenName } from './day';
import { thumbnailOf } from './day-view';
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
  const [others] = useState(() =>
    years
      .flatMap((group) => group.memories)
      .slice(1)
      .map((m) => m.proxies.thumbnail)
      .filter((url): url is string => url !== null),
  );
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
  const sources = [thumbnailOf(newest), ...others.map(sourceOf)];
  return {
    label: seenName(t, dayLabel(t, date, 'onThisDay.today'), seen),
    newestYear: newest.year,
    opening,
    tap: useTap(date, newest.year, sources[shown] as string | null),
    focusProps: ring.focusProps,
    pictures: sources.map((source, place) => ({
      key: place,
      source,
      shown: place === shown || undefined,
    })),
  };
}
