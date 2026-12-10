import { useRouter } from '@tanstack/react-router';
import { type MouseEvent, useSyncExternalStore } from 'react';
import { opensElsewhere } from '../../shared/opens-elsewhere';
import { placedOf } from './placement';

export function useOpening(date: string, year: number) {
  const { transitions } = useRouter().options.context;
  return useSyncExternalStore(transitions.subscribe, () => transitions.awaiting(date, year));
}

export function useFallbackHidden(date: string, year: number, failed: boolean) {
  return useOpening(date, year) && !failed;
}

export function useTap(date: string, year: number, image: string | null) {
  const { transitions } = useRouter().options.context;
  return (event: MouseEvent) => {
    if (opensElsewhere(event)) return;
    const thumbnail = event.currentTarget.querySelector('[data-thumbnail]') as Element;
    transitions.tap({ date, year, image, ...placedOf(thumbnail) });
  };
}
