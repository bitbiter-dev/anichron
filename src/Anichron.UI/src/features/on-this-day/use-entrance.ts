import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import type { ViewerHandle } from '../../shared/viewer';
import { reducesMotion } from '../../shared/reduced-motion';
import { motionTiming } from '../../shared/ui/motion-timing';
import { clipOf, inPlace, placedOf, placementOf, screenOf } from './placement';
import type { Leaving, Tap } from './transitions';

function inPlaceMotion() {
  const { x, y, scale } = inPlace();
  return { x, y, scale, clipPath: clipOf(inPlace()) };
}

export function useEntrance(date: string, year: number) {
  const { transitions } = useRouter().options.context;
  const [{ tap, placement }] = useState(() => {
    const tap = transitions.entrance(date, year);
    const placement = tap && !reducesMotion() ? placementOf(tap, screenOf()) : null;
    return { tap: tap as Tap, placement };
  });
  if (!placement) return { grows: false, entrance: 'fade' as const, tapped: null, motion: {} };
  const { x, y, scale } = placement;
  const timing = motionTiming();
  return {
    grows: true,
    entrance: 'grow' as const,
    tapped: tap.image,
    motion: {
      initial: { x, y, scale, clipPath: clipOf(placement) },
      animate: inPlaceMotion(),
      transition: {
        duration: timing.seconds('duration-story-open'),
        ease: timing.bezier('ease-story-grow'),
      },
    },
  };
}

export function tappedOpacity(growing: boolean) {
  return growing ? 1 : 0;
}

export function useCard(date: string, year: number, picture: Leaving['picture']) {
  const { transitions } = useRouter().options.context;
  const [card] = useState(() => (card: ViewerHandle['card']) => {
    transitions.show(date, year, {
      measure: () => placedOf(card() as HTMLDivElement),
      picture,
    });
  });
  return card;
}
