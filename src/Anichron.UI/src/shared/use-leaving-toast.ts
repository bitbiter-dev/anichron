import { useState, useSyncExternalStore } from 'react';
import type { QueuedToast, ToastAction, Toasts } from './toasts';
import { shrinkFrames } from './shrink';
import { motionTiming } from './ui/motion-timing';

function leave(shell: HTMLElement, card: HTMLElement, done: () => void) {
  const timing = motionTiming();
  const shrink = timing.milliseconds('duration-shrink');
  card.animate(
    shrinkFrames().map(({ opacity, scale }) => ({ opacity, transform: `scale(${String(scale)})` })),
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
}

function refocus(shell: HTMLElement) {
  if (!shell.contains(document.activeElement)) return;
  (shell.closest('[role="region"]') as HTMLElement).focus();
  shell.focus();
}

export function useLeavingToast(toasts: Toasts, toast: QueuedToast) {
  const leaving = useSyncExternalStore(toasts.leaving.watch, () => toasts.leaving.has(toast));
  const [play] = useState(() => (card: HTMLDivElement | null) => {
    if (!card) return;
    const shell = card.parentElement as HTMLElement;
    leave(shell, card, () => {
      refocus(shell);
      toasts.remove(toast.key);
    });
  });
  return {
    shell: { 'data-leaving': leaving || undefined },
    card: leaving ? play : undefined,
    press: ({ onAction }: ToastAction) => {
      if (toasts.close(toast.key)) onAction();
    },
  };
}
