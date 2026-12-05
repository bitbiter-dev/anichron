import { useRouter } from '@tanstack/react-router';
import { useCallback, useSyncExternalStore } from 'react';
import { reducesMotion } from '../../shared/reduced-motion';
import { closingFrames, screenOf } from './placement';

const closeMilliseconds = 400;

export function useClosing() {
  const { transitions } = useRouter().options.context;
  const closing = useSyncExternalStore(transitions.subscribe, transitions.closing);
  const play = useCallback(
    (element: HTMLDivElement) => {
      if (!closing) return undefined;
      const frames = closingFrames(closing.from, closing.to, screenOf(), reducesMotion());
      const animation = element.animate(frames, {
        duration: closeMilliseconds,
        easing: 'ease-in-out',
        fill: 'forwards',
      });
      animation.onfinish = () => {
        transitions.landed(closing.key);
      };
      return () => {
        animation.onfinish = null;
        animation.cancel();
      };
    },
    [closing, transitions],
  );
  return { closing, play };
}
