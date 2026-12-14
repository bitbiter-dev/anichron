import { type MotionStyle, useTransform } from 'motion/react';
import { useState } from 'react';
import type { ViewerHandle } from '../../shared/viewer';
import { barOpacity, crossingOffset, type StorySequence } from './navigation';

function chromeOf(growing: boolean) {
  return growing ? { opacity: 0, pointerEvents: 'none' as const } : undefined;
}

export function useStoryChrome(
  { track, card }: ViewerHandle,
  growing: boolean,
  { crosses }: StorySequence,
  onCard: (card: ViewerHandle['card']) => void,
) {
  const [registersCard] = useState(() => (node: HTMLDivElement | null) => {
    if (node) onCard(card);
  });
  const hidden = chromeOf(growing);
  return {
    registersCard,
    top: { ...hidden, x: useTransform(track, (x) => crossingOffset(x, crosses)) },
    controls: hidden,
    bar: {
      '--bar-opacity': useTransform(track, (x) => barOpacity(x, window.innerWidth, crosses)),
    } as MotionStyle,
  };
}
