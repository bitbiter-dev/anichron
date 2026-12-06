import { useRouter } from '@tanstack/react-router';
import { type MouseEvent, useSyncExternalStore } from 'react';
import { placedOf } from './placement';

export function useOpening(date: string, year: number) {
  const { transitions } = useRouter().options.context;
  return useSyncExternalStore(transitions.subscribe, () => transitions.awaiting(date, year));
}

export function useFallbackHidden(date: string, year: number, failed: boolean) {
  return useOpening(date, year) && !failed;
}

function modified(event: MouseEvent) {
  return event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey;
}

export function useTap(date: string, year: number, image: string | null) {
  const { transitions } = useRouter().options.context;
  return (event: MouseEvent) => {
    if (modified(event)) return;
    const thumbnail = event.currentTarget.querySelector('[data-thumbnail]') as Element;
    transitions.tap({ date, year, image, ...placedOf(thumbnail) });
  };
}
