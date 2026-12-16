import { type MouseEvent, type PointerEvent, useState } from 'react';
import { createTapGuard } from '../shared/frames';
import { listen } from '../shared/listen';
import { knobAt, knobPlace } from '../shared/ui/knob-place';
import type { useBarItems } from './bar-items';
import { createTabSwipe } from './tab-swipe';
import { useTabGo } from './use-tab-go';

type BarItem = ReturnType<typeof useBarItems>[number];

interface Held {
  start: number;
  place: number;
  dragging?: true;
}

export function useTabSwipe(tabs: readonly BarItem[]) {
  const { go, tap } = useTabGo(tabs);
  const [guard] = useState(createTapGuard);
  const [held, setHeld] = useState<Held>();
  const current = tabs.map((tab) => tab.current);
  const start = current.indexOf('page');
  if (held !== undefined && held.start !== start) setHeld(undefined);

  const onPointerDown = (event: PointerEvent<HTMLElement>) => {
    guard.pressStart();
    if (event.button !== 0) return;
    const swipe = createTabSwipe({
      count: tabs.length,
      start,
      width: event.currentTarget.getBoundingClientRect().width,
    });
    swipe.press(event.clientX, event.clientY);
    const stops = [
      listen(window, 'pointermove', (moved) => {
        const { clientX, clientY, timeStamp } = moved as globalThis.PointerEvent;
        const place = swipe.move(clientX, clientY, timeStamp);
        if (place === null) return;
        guard.dragStart();
        setHeld({ start, place, dragging: true });
      }),
      listen(window, 'pointerup', () => {
        end();
        const settled = swipe.release();
        if (settled === null) return;
        setHeld({ start, place: settled });
        if (settled !== start) go(tabs[settled] as BarItem);
      }),
      listen(window, 'pointercancel', () => {
        end();
        setHeld(undefined);
      }),
    ];
    function end() {
      for (const stop of stops) stop();
    }
  };

  const onClickCapture = (event: MouseEvent) => {
    if (event.detail === 0 || guard.tapped()) return;
    event.preventDefault();
    event.stopPropagation();
    guard.pressStart();
  };

  return {
    tap,
    pill: {
      knob: held ? knobAt(tabs.length, held.place) : knobPlace(current),
      dragging: held?.dragging,
      onPointerDownCapture: onPointerDown,
      onClickCapture,
    },
  };
}
