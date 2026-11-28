import { createChanges, onVisible } from '../shared/listen';

export function createLater() {
  const changes = createChanges();
  let later = false;
  function set(value: boolean) {
    later = value;
    changes.notify();
  }
  return {
    postponed: () => later,
    postpone: () => {
      set(true);
    },
    subscribe: (listener: () => void) => {
      const stopChanges = changes.subscribe(listener);
      const stopVisible = onVisible(() => {
        set(false);
      });
      return () => {
        stopVisible();
        stopChanges();
      };
    },
  };
}
