import { animate, type PanInfo, useMotionValue, useTransform } from 'motion/react';
import type { Gestures } from './viewer';
import { reducesMotion } from './reduced-motion';

const cardScale = 0.6;
const cardRadius = 24;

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

function barOpacity(x: number, width: number) {
  return Math.max(1 - (2 * Math.abs(x)) / width, 0);
}

export interface Pull {
  hold: () => void;
  drop: () => void;
}

function settledBy(move: ReturnType<Gestures['dragEnd']>) {
  const steps = { previous: -1, next: 1, close: 0 };
  return move ? steps[move] : 0;
}

export function useSwipe(gestures: Gestures, pull?: Pull) {
  const pulled = useMotionValue(0);
  const x = useMotionValue(0);
  const look = (value: number) => pullLook(value, window.innerHeight, reducesMotion());
  return {
    card: {
      y: useTransform(pulled, (value) => look(value).y),
      scale: useTransform(pulled, (value) => look(value).scale),
      borderRadius: useTransform(pulled, (value) => look(value).radius),
      touchAction: 'none',
    },
    track: { x },
    bar: { '--bar-opacity': useTransform(x, (value) => barOpacity(value, window.innerWidth)) },
    fill: { opacity: useTransform(pulled, (value) => look(value).fill) },
    backdrop: { opacity: useTransform(pulled, (value) => look(value).backdrop) },
    onPanStart: gestures.dragStart,
    onPan: (_: unknown, { offset }: PanInfo) => {
      const axis = gestures.drag(offset);
      if (axis === 'x') x.set(gestures.trackOffset(offset.x));
      if (axis === 'y') pulled.set(Math.max(offset.y, 0));
    },
    onPanEnd: (_: unknown, { offset, velocity }: PanInfo) => {
      pull?.hold();
      const move = gestures.dragEnd(offset, velocity, window.innerHeight);
      if (move !== 'close') pull?.drop();
      x.set(x.get() + settledBy(move) * window.innerWidth);
      if (reducesMotion()) x.set(0);
      else void animate(x, 0);
      void animate(pulled, 0);
    },
  };
}
