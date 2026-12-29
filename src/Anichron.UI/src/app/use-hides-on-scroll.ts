import { useState, useSyncExternalStore } from 'react';
import { listen } from '../shared/listen';

const threshold = 8;

function scrollRoom() {
  return document.documentElement.scrollHeight - window.innerHeight;
}

function position() {
  return Math.max(0, Math.min(window.scrollY, scrollRoom()));
}

function heightTakenBy(bar: HTMLElement) {
  return window.innerHeight - bar.getBoundingClientRect().top;
}

function createPillVisibility() {
  let start = position();
  let last = start;
  let hidden = false;
  let notify: () => void = () => undefined;
  return {
    hidden: () => hidden,
    attach: (bar: HTMLElement) =>
      listen(window, 'scroll', () => {
        const y = position();
        if (y < last) start = y;
        last = y;
        hidden = y - start > threshold && scrollRoom() >= heightTakenBy(bar);
        notify();
      }),
    subscribe: (onChange: () => void) => {
      notify = onChange;
      return () => undefined;
    },
    show: () => {
      start = last;
      hidden = false;
      notify();
    },
  };
}

export function useHidesOnScroll() {
  const [pill] = useState(createPillVisibility);
  return {
    hidden: useSyncExternalStore(pill.subscribe, pill.hidden),
    attach: pill.attach,
    show: pill.show,
  };
}
