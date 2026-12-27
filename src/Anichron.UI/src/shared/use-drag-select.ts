import { type PointerEvent, useState } from 'react';
import { createFirstFinger } from './first-finger';
import { lockPixels } from './frames';
import { listen } from './listen';
import { reducesMotion } from './reduced-motion';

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

export function slideOf(dx: number, dy: number) {
  if (Math.max(Math.abs(dx), Math.abs(dy)) < lockPixels) return null;
  return Math.abs(dx) > Math.abs(dy) ? 'paint' : 'scroll';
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
  const finger = createFirstFinger();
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

  function move(current: Drag<Base>, event: globalThis.PointerEvent) {
    ({ clientX: current.x, clientY: current.y } = event);
    follow(current);
    steer(current);
  }

  function begin(target: DragTarget<Base>, base: Base, index: number, x: number, y: number) {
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
      listen(
        window,
        'pointermove',
        finger.own((event) => {
          move(current, event);
        }),
      ),
      listen(window, 'pointerup', finger.own(end)),
      listen(window, 'pointercancel', finger.own(end)),
    ];
    // Stryker disable next-line ObjectLiteral
    window.addEventListener('touchmove', holdTouch, { passive: false });
    current.stop = () => {
      for (const stop of stops) stop();
      window.removeEventListener('touchmove', holdTouch);
    };
    drag = current;
  }

  function slide(target: DragTarget<Base>, index: number, x: number, y: number) {
    const stops: (() => void)[] = [];
    const quit = () => {
      for (const stop of stops) stop();
    };
    stops.push(
      listen(
        window,
        'pointermove',
        finger.own((event) => {
          const way = slideOf(event.clientX - x, event.clientY - y);
          if (way === null) return;
          quit();
          if (way === 'scroll') return;
          begin(target, target.begin(index), index, x, y);
          move(drag as Drag<Base>, event);
        }),
      ),
      listen(window, 'pointerup', finger.own(quit)),
      listen(window, 'pointercancel', finger.own(quit)),
    );
  }

  return {
    begin,
    slide,
    attach: (node: HTMLElement | null) => {
      list = node;
      const stop = finger.attach();
      return () => {
        stop();
        end();
      };
    },
    pressStart: () => {
      claimed = false;
    },
    claimed: () => claimed,
  };
}

export function useDragSelect<Base>(target: DragTarget<Base>) {
  const [drag] = useState(createDrag<Base>);

  const handle = (index: number) => (event: PointerEvent) => {
    if (event.button !== 0) return;
    drag.begin(target, target.begin(index), index, event.clientX, event.clientY);
  };

  return {
    attach: drag.attach,
    handle,
    hold: (index: number) => {
      drag.begin(target, target.hold(index), index, NaN, NaN);
    },
    press: (index: number, paints: boolean) => (event: PointerEvent) => {
      if (event.pointerType === 'touch') drag.slide(target, index, event.clientX, event.clientY);
      else if (paints) handle(index)(event);
    },
    pressStart: drag.pressStart,
    claimed: drag.claimed,
  };
}
