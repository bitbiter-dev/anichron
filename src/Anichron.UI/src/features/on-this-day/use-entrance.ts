import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import { reducesMotion } from '../../shared/reduced-motion';
import {
  clipOf,
  inPlace,
  placedOf,
  placementOf,
  screenOf,
  transitionMilliseconds,
} from './placement';
import type { Leaving, Tap } from './transitions';

function landed() {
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
  const [growing, setGrowing] = useState(true);
  if (!placement)
    return {
      growing: false,
      entrance: 'fade' as const,
      tapped: null,
      tappedOpacity: 0,
      motion: {},
      landing: () => undefined,
    };
  const { x, y, scale } = placement;
  return {
    growing,
    entrance: 'grow' as const,
    tapped: tap.image,
    tappedOpacity: growing ? 1 : 0,
    motion: {
      initial: { x, y, scale, clipPath: clipOf(placement) },
      animate: landed(),
      transition: { duration: transitionMilliseconds / 1000, ease: 'easeOut' as const },
    },
    landing: (landed: () => void) => () => {
      setGrowing(false);
      landed();
    },
  };
}

export function useCard(date: string, year: number, picture: Leaving['picture']) {
  const { transitions } = useRouter().options.context;
  const [card] = useState(() => (node: HTMLDivElement | null) => {
    if (node) transitions.show(date, year, { measure: () => placedOf(node), picture });
  });
  return card;
}
