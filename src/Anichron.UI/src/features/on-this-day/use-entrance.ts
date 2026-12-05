import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import { reducesMotion } from '../../shared/reduced-motion';
import { clipOf, placedOf, placementOf, screenOf } from './placement';
import type { Leaving } from './transitions';

const growSeconds = 0.4;
function landed() {
  return { x: 0, y: 0, scale: 1, clipPath: 'inset(0px 0px round 0px)' };
}

function openingLook() {
  return localStorage.getItem('anichron.openingLook') === 'grow' ? 'grow' : 'crossfade';
}

export function useEntrance(date: string, year: number) {
  const { transitions } = useRouter().options.context;
  const [{ tap, placement, look }] = useState(() => {
    const tap = transitions.entrance(date, year);
    const placement = tap && !reducesMotion() ? placementOf(tap, screenOf()) : null;
    return { tap, placement, look: openingLook() };
  });
  const [growing, setGrowing] = useState(placement !== null);
  if (!placement)
    return {
      growing: false,
      entrance: 'fade' as const,
      tapped: null,
      motion: {},
      landing: () => undefined,
    };
  const { x, y, scale } = placement;
  return {
    growing,
    entrance: 'grow' as const,
    tapped: look === 'crossfade' ? (tap?.image ?? null) : null,
    motion: {
      initial: { x, y, scale, clipPath: clipOf(placement) },
      animate: landed(),
      transition: { duration: growSeconds, ease: 'easeOut' as const },
    },
    landing: (landed: () => void) => () => {
      setGrowing(false);
      landed();
    },
  };
}

export function useShown(date: string, year: number, image: ReturnType<Leaving['image']>) {
  const { transitions } = useRouter().options.context;
  return (node: HTMLDivElement) =>
    transitions.show(date, year, { measure: () => placedOf(node), image: () => image });
}
