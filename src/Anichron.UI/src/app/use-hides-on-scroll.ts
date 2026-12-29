import { useState, useSyncExternalStore } from 'react';
import { createChanges, listen } from '../shared/listen';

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

function hidesFor(bar: HTMLElement) {
  const desktop = window.matchMedia('(min-width: 64rem)').matches;
  return !desktop && scrollRoom() >= heightTakenBy(bar);
}

function createPillVisibility() {
  let start = position();
  let last = start;
  let hidden = false;
  const changes = createChanges();
  return {
    hidden: () => hidden,
    attach: (bar: HTMLElement) =>
      listen(window, 'scroll', () => {
        const y = position();
        if (y < last) start = y;
        last = y;
        hidden = y - start > threshold && hidesFor(bar);
        changes.notify();
      }),
    subscribe: changes.subscribe,
    show: () => {
      start = last;
      hidden = false;
      changes.notify();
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
