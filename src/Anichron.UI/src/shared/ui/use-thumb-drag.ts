import { type PointerEvent, type RefObject, type SyntheticEvent, useRef } from 'react';
import type { SliderState } from 'react-aria-components';
import { axisOf } from '../frames';

interface Held {
  pointerId: number;
  x: number;
  y: number;
  percent: number;
  width: number;
  dragging: boolean;
}

function keepFromReactAria(event: SyntheticEvent) {
  event.stopPropagation();
}

export function useThumbDrag(state: SliderState, trackRef: RefObject<HTMLElement | null>) {
  const held = useRef<Held>(undefined);

  const heldBy = (event: PointerEvent) =>
    held.current?.pointerId === event.pointerId ? held.current : undefined;

  function release({ dragging }: Held) {
    held.current = undefined;
    if (dragging) state.setThumbDragging(0, false);
  }

  function undo(event: PointerEvent) {
    const last = heldBy(event);
    if (!last) return;
    state.setThumbPercent(0, last.percent);
    release(last);
  }

  return {
    style: { touchAction: 'pan-y' },
    onTouchStartCapture: keepFromReactAria,
    onMouseDownCapture: (event: SyntheticEvent) => {
      keepFromReactAria(event);
      event.preventDefault();
    },
    onPointerDownCapture: (event: PointerEvent<HTMLElement>) => {
      keepFromReactAria(event);
      if (state.isDisabled || held.current || event.button !== 0 || event.ctrlKey) return;
      event.currentTarget.setPointerCapture(event.pointerId);
      held.current = {
        pointerId: event.pointerId,
        x: event.clientX,
        y: event.clientY,
        percent: state.getThumbPercent(0),
        width: (trackRef.current as HTMLElement).getBoundingClientRect().width,
        dragging: false,
      };
    },
    onPointerMove: (event: PointerEvent) => {
      const current = heldBy(event);
      if (!current) return;
      const dx = event.clientX - current.x;
      if (!current.dragging) {
        const axis = axisOf(dx, event.clientY - current.y);
        if (axis === 'y') held.current = undefined;
        if (axis !== 'x') return;
        current.dragging = true;
        state.setThumbDragging(0, true);
      }
      state.setThumbPercent(0, current.percent + dx / current.width);
    },
    onPointerUp: (event: PointerEvent) => {
      const last = heldBy(event);
      if (!last) return;
      release(last);
      state.setFocusedThumb(0);
    },
    onPointerCancel: undo,
    onLostPointerCapture: undo,
  };
}
