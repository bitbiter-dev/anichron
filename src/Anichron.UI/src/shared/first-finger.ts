import { listen } from './listen';

export function createFirstFinger() {
  let first: number | null = null;

  const isOther = ({ pointerId }: Pick<PointerEvent, 'pointerId'>) =>
    first !== null && pointerId !== first;

  const onDown = (raw: Event) => {
    const event = raw as PointerEvent;
    if (!event.isPrimary && isOther(event)) event.stopPropagation();
    else first = event.pointerId;
  };

  const listenToFirst = (type: string, handler: (event: PointerEvent) => void) =>
    listen(window, type, (raw) => {
      const event = raw as PointerEvent;
      if (!isOther(event)) handler(event);
    });

  const onLift = () => {
    first = null;
  };

  return {
    isOther,
    listen: listenToFirst,
    attach: () => {
      const stops = [
        listen(window, 'pointerdown', onDown, { capture: true }),
        listenToFirst('pointerup', onLift),
        listenToFirst('pointercancel', onLift),
      ];
      return () => {
        for (const stop of stops) stop();
      };
    },
  };
}

export type FirstFinger = ReturnType<typeof createFirstFinger>;
