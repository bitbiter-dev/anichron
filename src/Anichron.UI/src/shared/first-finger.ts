import { listen } from './listen';

export function createFirstFinger() {
  let first: number | null = null;

  const isOther = (event: Event) => first !== null && (event as PointerEvent).pointerId !== first;

  const onDown = (event: Event) => {
    const { isPrimary, pointerId } = event as PointerEvent;
    if (!isPrimary && isOther(event)) event.stopPropagation();
    else first = pointerId;
  };

  const own = (handler: (event: PointerEvent) => void) => (event: Event) => {
    if (!isOther(event)) handler(event as PointerEvent);
  };

  const onLift = own(() => {
    first = null;
  });

  return {
    own,
    attach: () => {
      const stops = [
        listen(window, 'pointerdown', onDown, true),
        listen(window, 'pointerup', onLift, true),
        listen(window, 'pointercancel', onLift, true),
      ];
      return () => {
        for (const stop of stops) stop();
      };
    },
  };
}
