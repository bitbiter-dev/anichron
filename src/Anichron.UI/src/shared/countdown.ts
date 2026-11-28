import { createChanges } from './listen';

export function createCountdown(initialSeconds: number) {
  const changes = createChanges();
  let subscribed = false;
  let deadline = 0;
  let remaining = 0;
  let timer: ReturnType<typeof setTimeout> | undefined;

  function schedule() {
    clearTimeout(timer);
    if (subscribed && remaining > 0)
      timer = setTimeout(tick, deadline - Date.now() - (remaining - 1) * 1000);
  }

  function tick() {
    remaining = Math.max(0, Math.ceil((deadline - Date.now()) / 1000));
    changes.notify();
    schedule();
  }

  function start(seconds: number) {
    deadline = Date.now() + seconds * 1000;
    remaining = seconds;
    changes.notify();
    schedule();
  }

  start(initialSeconds);

  return {
    remaining: () => remaining,
    start,
    subscribe: (listener: () => void) => {
      subscribed = true;
      const stopListening = changes.subscribe(listener);
      schedule();
      return () => {
        subscribed = false;
        clearTimeout(timer);
        stopListening();
      };
    },
  };
}
