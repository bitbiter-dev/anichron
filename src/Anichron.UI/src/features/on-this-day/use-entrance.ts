import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import type { ViewerHandle } from '../../shared/viewer';
import { contained, cropped, placedOf, screenOf } from '../../shared/pop';
import type { Leaving } from './transitions';

export function useEntrance(date: string, year: number) {
  const { transitions } = useRouter().options.context;
  const [entrance] = useState(() => {
    const tap = transitions.entrance(date, year);
    if (!tap?.pops) return { pops: false, entrance: 'fade' as const, standIn: null };
    return {
      pops: true,
      entrance: 'pop' as const,
      standIn: {
        image: tap.image,
        frames: { from: cropped(tap.box, tap.picture), to: contained(screenOf(), tap.picture) },
      },
    };
  });
  return entrance;
}

export function hiddenWhileGrowing(growing: boolean) {
  return growing ? { opacity: 0, pointerEvents: 'none' as const } : undefined;
}

export function tappedOpacity(growing: boolean) {
  return growing ? 1 : 0;
}

export function useLeaving(date: string, year: number, picture: Leaving['picture']) {
  const { transitions } = useRouter().options.context;
  const [onShown] = useState(() => ({ card, dims, cuts }: ViewerHandle) => {
    transitions.show(date, year, {
      measure: () => placedOf(card() as HTMLDivElement),
      dims,
      cuts,
      picture,
    });
  });
  return onShown;
}
