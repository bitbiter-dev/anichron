import { useRouter } from '@tanstack/react-router';
import { type MouseEvent, useSyncExternalStore } from 'react';
import type { User } from '../../api/session';
import { animationsOf } from '../../shared/animations';
import { opensElsewhere } from '../../shared/opens-elsewhere';
import { hasArea, pictureOf, placedOf } from '../../shared/pop';

export function useOpening(date: string, year: number) {
  const { transitions } = useRouter().options.context;
  return useSyncExternalStore(transitions.subscribe, () => transitions.awaiting(date, year));
}

export function useFallbackHidden(date: string, year: number, failed: boolean) {
  return useOpening(date, year) && !failed;
}

export function useThumbnail(date: string, year: number) {
  const { transitions } = useRouter().options.context;
  return {
    opening: useOpening(date, year),
    away: useSyncExternalStore(transitions.subscribe, () => transitions.away(date, year)),
    landing: useSyncExternalStore(transitions.subscribe, () => transitions.landing(date, year)),
  };
}

export function useTap(date: string, year: number, image: string | null) {
  const { api, transitions } = useRouter().options.context;
  return (event: MouseEvent) => {
    if (opensElsewhere(event)) return;
    const thumbnail = event.currentTarget.querySelector('[data-thumbnail]') as Element;
    const box = placedOf(thumbnail);
    transitions.tap({
      date,
      year,
      image,
      box,
      picture: pictureOf(
        thumbnail.querySelector<HTMLImageElement>('[data-shown] img') ??
          thumbnail.querySelector('img'),
        box,
      ),
      pops: hasArea(box) && animationsOf(api.session.user() as User).opening,
      measure: () => (thumbnail.isConnected ? placedOf(thumbnail) : null),
    });
  };
}
