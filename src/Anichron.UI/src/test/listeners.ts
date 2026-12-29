import { flushSync } from 'react-dom';
import { onTestFinished } from 'vitest';

type AddedListener = readonly [
  EventTarget,
  string,
  EventListenerOrEventListenerObject | null,
  boolean | EventListenerOptions | undefined,
];

export function listenersAddedBy<T>(make: () => T) {
  const added: AddedListener[] = [];
  const targets: EventTarget[] = [window, document];
  const originals = targets.map((target) => {
    const own = Object.hasOwn(target, 'addEventListener');
    const before = Reflect.get<EventTarget, 'addEventListener'>(target, 'addEventListener');
    const add = target.addEventListener.bind(target);
    target.addEventListener = (
      type: string,
      listener: EventListenerOrEventListenerObject | null,
      options?: boolean | AddEventListenerOptions,
    ) => {
      added.push([target, type, listener, options]);
      add(type, listener, options);
    };
    return () => {
      if (own) target.addEventListener = before;
      else Reflect.deleteProperty(target, 'addEventListener');
    };
  });
  try {
    const made = make();
    const remove = () => {
      for (const [target, type, listener, options] of added.splice(0)) {
        target.removeEventListener(type, listener, options);
      }
    };
    return { made, remove };
  } finally {
    for (const restore of originals) restore();
  }
}

export function rendersBetweenListeners(type: string) {
  const render = () => {
    flushSync(() => undefined);
  };
  window.addEventListener(type, render);
  onTestFinished(() => {
    window.removeEventListener(type, render);
  });
}
