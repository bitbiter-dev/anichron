import { type PointerEvent, useId, useRef, useState } from 'react';
import { useFocusWithin } from 'react-aria';
import { offsetOf, type Sample, settles, startsDrag, swipeReveal, velocityOf } from './swipe-row';

interface Track {
  x: number;
  y: number;
  base: number;
  dragging: boolean;
  last: Sample;
  before: Sample;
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
  const base = open && !isDisabled ? -swipeReveal() : 0;
  const { focusWithinProps } = useFocusWithin({
    onBlurWithin: () => {
      onOpenChange(false);
    },
  });

  function end() {
    const last = track.current;
    track.current = undefined;
    setDrag(undefined);
    if (last?.dragging)
      onOpenChange(
        settles(offsetOf(last.base, last.last.x - last.x), velocityOf(last.before, last.last)),
      );
  }

  return {
    actionIds,
    ariaActions: actionIds.join(' ') || undefined,
    offset: drag ?? base,
    dragging: drag !== undefined,
    reveal: swipeReveal(),
    pointer: {
      onPointerDown: (event: PointerEvent<HTMLElement>) => {
        if (isDisabled) return;
        const sample = sampleOf(event);
        track.current = {
          x: event.clientX,
          y: event.clientY,
          base,
          dragging: false,
          last: sample,
          before: sample,
        };
      },
      onPointerMove: (event: PointerEvent<HTMLElement>) => {
        const current = track.current;
        if (!current) return;
        const dx = event.clientX - current.x;
        if (!current.dragging) {
          if (!startsDrag(dx, event.clientY - current.y)) return;
          event.currentTarget.setPointerCapture(event.pointerId);
          current.dragging = true;
        }
        current.before = current.last;
        current.last = sampleOf(event);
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
