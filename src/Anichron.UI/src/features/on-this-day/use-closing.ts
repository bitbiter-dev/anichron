import { useRouter } from '@tanstack/react-router';
import { useState, useSyncExternalStore } from 'react';
import { type Box, closingTiming, contained, cropped, pop, pressed } from '../../shared/pop';
import { motionTiming } from '../../shared/ui/motion-timing';
import type { Closing } from './transitions';

export function useClosing() {
  const { transitions } = useRouter().options.context;
  return useSyncExternalStore(transitions.subscribe, transitions.closing);
}

function framesOf({ from, to, picture }: Closing) {
  const thumbnail = to?.pops ? to.measure() : null;
  return thumbnail && { from: contained(from, picture), to: cropped(pressed(thumbnail), picture) };
}

export function placeOf({ x, y, width, height, radius }: Box) {
  return { left: x, top: y, width, height, borderRadius: radius };
}

export function useShrinking(closing: Closing) {
  const { transitions } = useRouter().options.context;
  const [shrinking] = useState(() => {
    const frames = framesOf(closing);
    if (frames)
      return {
        pops: true,
        play: (frame: HTMLDivElement) => pop(frame, frames, closingTiming(), transitions.shrunk),
      };
    return {
      pops: false,
      play: (element: HTMLDivElement) => {
        const timing = motionTiming();
        const animation = element.animate([{ opacity: 1 }, { opacity: 0 }], {
          duration: timing.milliseconds('duration-story-fade-out'),
          easing: timing.easing('ease-swing'),
          fill: 'forwards',
        });
        animation.onfinish = transitions.shrunk;
        return () => {
          animation.cancel();
        };
      },
    };
  });
  return shrinking;
}
