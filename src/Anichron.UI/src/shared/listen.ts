export function listen(
  target: EventTarget,
  type: string,
  handler: (event: Event) => void,
  capture = false,
) {
  target.addEventListener(type, handler, capture);
  return () => {
    target.removeEventListener(type, handler, capture);
  };
}

export function isVisible() {
  return document.visibilityState === 'visible';
}

export function onVisibilityChange(changed: () => void) {
  return listen(document, 'visibilitychange', changed);
}

export function onVisible(handler: () => void) {
  return onVisibilityChange(() => {
    if (isVisible()) handler();
  });
}

export function createChanges() {
  const changes = new EventTarget();
  return {
    notify: () => {
      changes.dispatchEvent(new Event('change'));
    },
    subscribe: (listener: () => void) => listen(changes, 'change', listener),
  };
}
