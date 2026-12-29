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

  function end(event: PointerEvent) {
    const last = held.current;
    if (last?.pointerId !== event.pointerId) return false;
    held.current = undefined;
    if (last.dragging) state.setThumbDragging(0, false);
    return true;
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
      const current = held.current;
      if (current?.pointerId !== event.pointerId) return;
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
      if (end(event)) state.setFocusedThumb(0);
    },
    onPointerCancel: end,
  };
}
