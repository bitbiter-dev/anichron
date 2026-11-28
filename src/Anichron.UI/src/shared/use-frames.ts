import type { PanInfo } from 'motion/react';
import { type UIEvent, useCallback, useState, useSyncExternalStore } from 'react';
import { usePress } from 'react-aria/usePress';
import { clampFrame, createFrames, swipeOf } from './frames';

export type FrameViewer = ReturnType<typeof useFrames>;

export function useFrames(count: number, close: () => void, start = 0) {
  const [frames] = useState(() => createFrames(start));
  const subscribe = useCallback(
    (listener: () => void) => frames.subscribe(count, listener),
    [frames, count],
  );
  const current = clampFrame(useSyncExternalStore(subscribe, frames.chosen), count);

  const { pressProps } = usePress({
    onPressStart: frames.pressStart,
    onPress: ({ x }) => {
      if (frames.tapped()) frames.moveBy(x < innerWidth / 2 ? -1 : 1, count);
    },
  });

  return {
    current,
    place: current + 1,
    attach: frames.attach,
    pressProps,
    moveBy: (step: number) => () => {
      frames.moveBy(step, count);
    },
    onScroll: ({ currentTarget }: UIEvent<HTMLElement>) => {
      frames.scrolled(currentTarget);
    },
    onDragStart: frames.dragStart,
    onDragEnd: (_: unknown, { offset, velocity }: PanInfo) => {
      if (swipeOf(offset, velocity, innerHeight) === 'down') close();
    },
  };
}
