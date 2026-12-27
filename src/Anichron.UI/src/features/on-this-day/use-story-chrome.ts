import { type MotionStyle, useTransform } from 'motion/react';
import { useState } from 'react';
import type { ViewerHandle } from '../../shared/viewer';
import { barOpacity, crossingOffset, type StorySequence } from './navigation';

export function useStoryChrome(
  handle: ViewerHandle,
  { crosses }: StorySequence,
  onCard: (handle: ViewerHandle) => void,
) {
  const { track } = handle;
  const [registersCard] = useState(() => (node: HTMLDivElement | null) => {
    if (node) onCard(handle);
  });
  return {
    registersCard,
    top: { x: useTransform(track, (x) => crossingOffset(x, crosses)) },
    bar: {
      '--bar-opacity': useTransform(track, (x) => barOpacity(x, window.innerWidth, crosses)),
    } as MotionStyle,
  };
}
