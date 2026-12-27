import { animate, type PanInfo, useMotionValue, useTransform } from 'motion/react';
import { useState } from 'react';
import type { Dims, Gestures } from './viewer';
import { cardRadius } from './pop';
import { reducesMotion } from './reduced-motion';

const cardScale = 0.6;

function pullLook(pulled: number, height: number, reduced: boolean) {
  const share = Math.min(pulled / height, 1);
  const shrinks = !reduced && share > 0;
  return {
    y: reduced ? 0 : pulled,
    backdrop: 1 - share,
    fill: reduced ? 1 - share : 1,
    scale: shrinks ? 1 - share * (1 - cardScale) : 1,
    radius: shrinks ? cardRadius : 0,
  };
}

function settledBy(move: ReturnType<Gestures['dragEnd']>) {
  const steps = { previous: -1, next: 1, close: 0 };
  return move ? steps[move] : 0;
}

export function useSwipe(gestures: Gestures) {
  const pulled = useMotionValue(0);
  const x = useMotionValue(0);
  const look = (value: number) => pullLook(value, window.innerHeight, reducesMotion());
  const fill = useTransform(pulled, (value) => look(value).fill);
  const backdrop = useTransform(pulled, (value) => look(value).backdrop);
  const [dims] = useState(() => (): Dims => ({ backdrop: backdrop.get(), fill: fill.get() }));
  return {
    dims,
    card: {
      y: useTransform(pulled, (value) => look(value).y),
      scale: useTransform(pulled, (value) => look(value).scale),
      borderRadius: useTransform(pulled, (value) => look(value).radius),
      touchAction: 'none',
    },
    track: { x },
    fill: { opacity: fill },
    backdrop: { opacity: backdrop },
    onPanStart: gestures.dragStart,
    onPan: (_: unknown, { offset }: PanInfo) => {
      const axis = gestures.drag(offset);
      if (axis === 'x') {
        x.stop();
        x.set(gestures.trackOffset(offset.x));
      }
      if (axis === 'y') {
        pulled.stop();
        pulled.set(Math.max(offset.y, 0));
      }
    },
    onPanEnd: (_: unknown, { offset, velocity }: PanInfo) => {
      const move = gestures.dragEnd(offset, velocity, window.innerHeight);
      x.set(x.get() + settledBy(move) * window.innerWidth);
      if (reducesMotion()) x.set(0);
      else void animate(x, 0);
      if (move !== 'close') void animate(pulled, 0);
    },
  };
}
