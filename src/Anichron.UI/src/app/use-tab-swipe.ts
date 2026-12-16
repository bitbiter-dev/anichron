import { type MouseEvent, type PointerEvent, useState } from 'react';
import { createTapGuard } from '../shared/frames';
import { listen } from '../shared/listen';
import { knobAt, knobPlace } from '../shared/ui/knob-place';
import type { BarItem } from './bar-items';
import { createTabSwipe } from './tab-swipe';
import { useTabGo } from './use-tab-go';

interface Held {
  start: number;
  place: number;
  dragging?: true;
}

function createListening() {
  let stops: (() => void)[] = [];
  function end() {
    for (const stop of stops) stop();
    stops = [];
  }
  return {
    start: (next: (() => void)[]) => {
      stops = next;
    },
    end,
    attach: () => end,
  };
}

export function useTabSwipe(tabs: readonly BarItem[]) {
  const { go, tap } = useTabGo(tabs);
  const [guard] = useState(createTapGuard);
  const [listening] = useState(createListening);
  const [held, setHeld] = useState<Held>();
  const current = tabs.map((tab) => tab.current);
  const start = current.indexOf('page');
  if (held !== undefined && held.start !== start) {
    listening.end();
    setHeld(undefined);
  }

  const onPointerDownCapture = (event: PointerEvent<HTMLElement>) => {
    guard.pressStart();
    if (event.button !== 0) return;
    listening.end();
    setHeld(undefined);
    const swipe = createTabSwipe({
      count: tabs.length,
      start,
      width: event.currentTarget.getBoundingClientRect().width,
      x: event.clientX,
      y: event.clientY,
    });
    const own = (handle: (pointer: globalThis.PointerEvent) => void) => (raw: Event) => {
      const pointer = raw as globalThis.PointerEvent;
      if (pointer.pointerId === event.pointerId) handle(pointer);
    };
    listening.start([
      listen(
        window,
        'pointermove',
        own(({ clientX, clientY, timeStamp }) => {
          const place = swipe.move(clientX, clientY, timeStamp);
          if (place === null) return;
          guard.dragStart();
          setHeld({ start, place, dragging: true });
        }),
      ),
      listen(
        window,
        'pointerup',
        own(({ timeStamp }) => {
          listening.end();
          const settled = swipe.release(timeStamp);
          if (settled === null) return;
          setHeld({ start, place: settled });
          if (settled !== start) go(tabs[settled] as BarItem);
        }),
      ),
      listen(
        window,
        'pointercancel',
        own(() => {
          listening.end();
          setHeld(undefined);
        }),
      ),
    ]);
  };

  const onClickCapture = (event: MouseEvent) => {
    if (guard.tapped()) return;
    event.preventDefault();
    guard.pressStart();
  };

  return {
    tap,
    pill: {
      knob: held ? knobAt(tabs.length, held.place) : knobPlace(current),
      dragging: held?.dragging,
      ref: listening.attach,
      onPointerDownCapture,
      onClickCapture,
      onKeyDownCapture: guard.pressStart,
      onDragStart: (event: MouseEvent) => {
        event.preventDefault();
      },
    },
  };
}
