import { type PointerEvent, useState } from 'react';
import { listen } from '../../shared/listen';
import { reducesMotion } from '../../shared/reduced-motion';

const edgePixels = 80;
const glidePixels = 12;
const glideMilliseconds = 16;
const jumpShare = 0.5;
const jumpMilliseconds = 400;

export interface DragTarget<Base> {
  begin: (index: number) => Base;
  hold: (index: number) => Base;
  paint: (base: Base, ids: readonly string[], from: number, to: number) => void;
}

interface Drag<Base> {
  target: DragTarget<Base>;
  base: Base;
  from: number;
  last: number;
  x: number;
  y: number;
  stop: () => void;
  scrolling?: ReturnType<typeof setInterval>;
}

export function edgeDirection(y: number, height: number) {
  if (y < edgePixels) return -1;
  return y > height - edgePixels ? 1 : 0;
}

export function autoScroll(direction: number, reduced: boolean, height: number) {
  return reduced
    ? { pixels: direction * Math.round(height * jumpShare), every: jumpMilliseconds }
    : { pixels: direction * glidePixels, every: glideMilliseconds };
}

function rowAt(x: number, y: number) {
  const row = document.elementFromPoint(x, y)?.closest<HTMLElement>('[data-index]');
  return row ? Number(row.dataset.index) : null;
}

function idsIn(list: HTMLElement) {
  return [...list.querySelectorAll<HTMLElement>('[data-index]')].map(
    ({ dataset }) => dataset.id as string,
  );
}

function createDrag<Base>() {
  let drag: Drag<Base> | null = null;
  let claimed: boolean | undefined;
  let list: HTMLElement | null = null;

  function follow(current: Drag<Base>) {
    const index = rowAt(current.x, current.y);
    if (index === null) return;
    // Stryker disable next-line ConditionalExpression
    if (index === current.last) return;
    current.last = index;
    claimed = true;
    current.target.paint(current.base, idsIn(list as HTMLElement), current.from, index);
  }

  function steer(current: Drag<Base>) {
    clearInterval(current.scrolling);
    const direction = edgeDirection(current.y, innerHeight);
    if (direction === 0) return;
    const { pixels, every } = autoScroll(direction, reducesMotion(), innerHeight);
    current.scrolling = setInterval(() => {
      scrollBy(0, pixels);
      follow(current);
    }, every);
  }

  function end() {
    if (!drag) return;
    clearInterval(drag.scrolling);
    drag.stop();
    drag = null;
  }

  return {
    begin(target: DragTarget<Base>, base: Base, index: number, x: number, y: number) {
      end();
      const holdTouch = (event: Event) => {
        event.preventDefault();
      };
      const current: Drag<Base> = {
        target,
        base,
        from: index,
        last: index,
        x,
        y,
        stop: () => undefined,
      };
      const stops = [
        listen(window, 'pointermove', (event) => {
          ({ clientX: current.x, clientY: current.y } = event as globalThis.PointerEvent);
          follow(current);
          steer(current);
        }),
        listen(window, 'pointerup', end),
        listen(window, 'pointercancel', end),
      ];
      // Stryker disable next-line ObjectLiteral
      window.addEventListener('touchmove', holdTouch, { passive: false });
      current.stop = () => {
        for (const stop of stops) stop();
        window.removeEventListener('touchmove', holdTouch);
      };
      drag = current;
    },
    attach: (node: HTMLElement | null) => {
      list = node;
      return end;
    },
    pressStart: () => {
      claimed = false;
    },
    claimed: () => claimed,
  };
}

export function useDragSelect<Base>(target: DragTarget<Base>) {
  const [drag] = useState(createDrag<Base>);

  return {
    attach: drag.attach,
    handle: (index: number) => (event: PointerEvent) => {
      if (event.button !== 0) return;
      drag.begin(target, target.begin(index), index, event.clientX, event.clientY);
    },
    hold: (index: number) => {
      drag.begin(target, target.hold(index), index, NaN, NaN);
    },
    pressStart: drag.pressStart,
    claimed: drag.claimed,
  };
}
