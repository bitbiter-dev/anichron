import { useState, useSyncExternalStore } from 'react';
import type { QueuedToast, ToastAction, Toasts } from './toasts';
import { motionTiming } from './ui/motion-timing';

function leave(shell: HTMLElement, card: HTMLElement, done: () => void) {
  const timing = motionTiming();
  const shrink = timing.milliseconds('duration-shrink');
  const shrinking = card.animate(
    [
      { opacity: 1, transform: 'scale(1)' },
      { opacity: 0, transform: 'scale(0.6)' },
    ],
    { duration: shrink, easing: timing.easing('ease-shrink'), fill: 'forwards' },
  );
  const collapsing = shell.animate(
    [
      { height: `${String(shell.offsetHeight)}px`, paddingTop: getComputedStyle(shell).paddingTop },
      { height: '0px', paddingTop: '0px' },
    ],
    {
      delay: shrink,
      duration: timing.milliseconds('duration-base'),
      easing: timing.easing('ease-sheet'),
      fill: 'forwards',
    },
  );
  collapsing.onfinish = done;
  return () => {
    shrinking.cancel();
    collapsing.cancel();
  };
}

export function useLeavingToast(toasts: Toasts, toast: QueuedToast) {
  const leaving = useSyncExternalStore(toasts.leaving.watch, () => toasts.leaving.has(toast));
  const [play] = useState(
    () => (card: HTMLDivElement) =>
      leave(card.parentElement as HTMLElement, card, () => {
        toasts.remove(toast.key);
      }),
  );
  return {
    shell: { 'data-leaving': leaving || undefined },
    card: leaving ? play : undefined,
    press: ({ onAction }: ToastAction) => {
      if (toasts.close(toast.key)) onAction();
    },
  };
}
