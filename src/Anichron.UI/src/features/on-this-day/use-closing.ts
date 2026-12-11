import { useRouter } from '@tanstack/react-router';
import { useState, useSyncExternalStore } from 'react';
import { reducesMotion } from '../../shared/reduced-motion';
import { motionTiming } from '../../shared/ui/motion-timing';
import { closingFrames, screenOf } from './placement';
import type { Closing } from './transitions';

export function useClosing() {
  const { transitions } = useRouter().options.context;
  return useSyncExternalStore(transitions.subscribe, transitions.closing);
}

export function useShrinking({ from, to }: Closing) {
  const { transitions } = useRouter().options.context;
  const [play] = useState(() => (element: HTMLDivElement) => {
    const timing = motionTiming();
    const frames = closingFrames(from, to, screenOf(), reducesMotion());
    const animation = element.animate(frames, {
      duration: timing.milliseconds('duration-story-open'),
      easing: timing.easing('ease-story-shrink'),
      fill: 'forwards',
    });
    animation.onfinish = transitions.shrunk;
    return () => {
      animation.cancel();
    };
  });
  return play;
}
