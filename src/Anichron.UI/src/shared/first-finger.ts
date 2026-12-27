import { listen } from './listen';

type Handler = (event: PointerEvent) => void;

export function createFirstFinger() {
  let first: number | null = null;

  const isOther = ({ pointerId }: PointerEvent) => first !== null && pointerId !== first;

  const onDown = (raw: Event) => {
    const event = raw as PointerEvent;
    if (!event.isPrimary && isOther(event)) event.stopPropagation();
    else first = event.pointerId;
  };

  const listenToFirst = (type: string, handler: Handler, capture?: true) =>
    listen(
      window,
      type,
      (raw) => {
        const event = raw as PointerEvent;
        if (!isOther(event)) handler(event);
      },
      capture,
    );

  const onLift = () => {
    first = null;
  };

  return {
    listen: (type: string, handler: Handler) => listenToFirst(type, handler),
    attach: () => {
      const stops = [
        listen(window, 'pointerdown', onDown, true),
        listenToFirst('pointerup', onLift, true),
        listenToFirst('pointercancel', onLift, true),
      ];
      return () => {
        for (const stop of stops) stop();
      };
    },
  };
}

export type FirstFinger = ReturnType<typeof createFirstFinger>;
