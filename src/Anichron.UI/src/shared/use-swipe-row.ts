import { type PointerEvent, useId, useRef, useState } from 'react';
import { useFocusWithin } from 'react-aria';
import { createFirstFinger } from './first-finger';
import { axisOf, type Sample, sampled, speedOf } from './frames';
import { offsetOf, settles, swipeReveal } from './swipe-row';

interface Track {
  pointerId: number;
  x: number;
  y: number;
  base: number;
  dragging: boolean;
  last: Sample;
  earlier: Sample | undefined;
}

export interface SwipeRowOptions {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  isDisabled: boolean;
}

function sampleOf(event: PointerEvent) {
  return { x: event.clientX, at: event.timeStamp };
}

export function useSwipeRow(
  { open, onOpenChange, isDisabled }: SwipeRowOptions,
  actionCount: number,
) {
  const id = useId();
  const actionIds = Array.from({ length: actionCount }, (_, index) => `${id}-${String(index)}`);
  const [drag, setDrag] = useState<number>();
  const track = useRef<Track>(undefined);
  const [finger] = useState(createFirstFinger);
  const base = open && !isDisabled ? -swipeReveal() : 0;
  const { focusWithinProps } = useFocusWithin({
    onBlurWithin: () => {
      onOpenChange(false);
    },
  });

  function end(event: PointerEvent) {
    const last = track.current;
    if (last?.pointerId !== event.pointerId) return;
    track.current = undefined;
    setDrag(undefined);
    if (last.dragging)
      onOpenChange(
        settles(
          offsetOf(last.base, last.last.x - last.x),
          speedOf(last.last, last.earlier, event.timeStamp),
        ),
      );
  }

  return {
    attach: finger.attach,
    actionIds,
    ariaActions: actionIds.join(' ') || undefined,
    offset: drag ?? base,
    dragging: drag !== undefined,
    reveal: swipeReveal(),
    pointer: {
      onPointerDown: (event: PointerEvent<HTMLElement>) => {
        if (isDisabled || track.current?.dragging) return;
        track.current = {
          pointerId: event.pointerId,
          x: event.clientX,
          y: event.clientY,
          base,
          dragging: false,
          last: sampleOf(event),
          earlier: undefined,
        };
      },
      onPointerMove: (event: PointerEvent<HTMLElement>) => {
        if (event.buttons === 0) {
          end(event);
          return;
        }
        const current = track.current;
        if (current?.pointerId !== event.pointerId) return;
        const dx = event.clientX - current.x;
        if (!current.dragging) {
          const axis = axisOf(dx, event.clientY - current.y);
          if (axis === 'y') track.current = undefined;
          if (axis !== 'x') return;
          event.currentTarget.setPointerCapture(event.pointerId);
          current.dragging = true;
        }
        Object.assign(current, sampled(current.last, current.earlier, sampleOf(event)));
        setDrag(offsetOf(current.base, dx));
      },
      onPointerUp: end,
      onPointerCancel: end,
    },
    onActionFocus: () => {
      onOpenChange(true);
    },
    focusWithin: focusWithinProps,
  };
}

export function useOpenRow() {
  const [open, setOpen] = useState<string>();
  return (key: string) => ({
    open: open === key,
    onOpenChange: (opened: boolean) => {
      setOpen((last) => (opened ? key : last === key ? undefined : last));
    },
  });
}
