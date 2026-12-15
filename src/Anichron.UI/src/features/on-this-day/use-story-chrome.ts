import { type MotionStyle, useTransform } from 'motion/react';
import { useState } from 'react';
import type { ViewerHandle } from '../../shared/viewer';
import { barOpacity, crossingOffset, type StorySequence } from './navigation';

export function useStoryChrome(
  { track, card }: ViewerHandle,
  { crosses }: StorySequence,
  onCard: (card: ViewerHandle['card']) => void,
) {
  const [registersCard] = useState(() => (node: HTMLDivElement | null) => {
    if (node) onCard(card);
  });
  return {
    registersCard,
    top: { x: useTransform(track, (x) => crossingOffset(x, crosses)) },
    bar: {
      '--bar-opacity': useTransform(track, (x) => barOpacity(x, window.innerWidth, crosses)),
    } as MotionStyle,
  };
}
