import { useRouter } from '@tanstack/react-router';
import { useCallback, useSyncExternalStore } from 'react';
import { reducesMotion } from '../../shared/reduced-motion';
import { closingFrames, screenOf, transitionMilliseconds } from './placement';
import type { Closing } from './transitions';

export function useClosing() {
  const { transitions } = useRouter().options.context;
  return useSyncExternalStore(transitions.subscribe, transitions.closing);
}

export function useShrinking(closing: Closing) {
  const { transitions } = useRouter().options.context;
  return useCallback(
    (element: HTMLDivElement) => {
      const frames = closingFrames(closing.from, closing.to, screenOf(), reducesMotion());
      const animation = element.animate(frames, {
        duration: transitionMilliseconds,
        easing: 'ease-in-out',
        fill: 'forwards',
      });
      animation.onfinish = transitions.landed;
      return () => {
        animation.cancel();
      };
    },
    [closing, transitions],
  );
}
