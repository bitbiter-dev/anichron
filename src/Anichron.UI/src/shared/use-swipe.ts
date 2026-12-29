import {
  animate,
  type MotionValue,
  type PanInfo,
  useMotionValue,
  useTransform,
} from 'motion/react';
import { type RefObject, useState } from 'react';
import type { Gestures, Step } from './viewer';
import { cardRadius } from './pop';
import { reducesMotion } from './reduced-motion';

const cardScale = 0.6;

function pullLook(pulled: number, height: number) {
  const share = Math.min(pulled / height, 1);
  return {
    y: pulled,
    backdrop: 1 - share,
    scale: 1 - share * (1 - cardScale),
    radius: share > 0 ? cardRadius : 0,
  };
}

function settle(value: MotionValue<number>) {
  if (reducesMotion()) value.set(0);
  else void animate(value, 0);
}

function stepsOf(track: HTMLElement) {
  const steps: Partial<Record<Step | 'close', number>> = {};
  for (const neighbour of track.querySelectorAll<HTMLElement>('[data-neighbour]')) {
    const { dataset, offsetLeft, offsetWidth } = neighbour;
    steps[dataset.neighbour as Step] = offsetLeft + offsetWidth / 2 - track.offsetWidth / 2;
  }
  return steps;
}

export function useSwipe(gestures: Gestures, track: RefObject<HTMLDivElement | null>) {
  const pulled = useMotionValue(0);
  const x = useMotionValue(0);
  const look = (value: number) => pullLook(reducesMotion() ? 0 : value, window.innerHeight);
  const backdrop = useTransform(pulled, (value) => look(value).backdrop);
  const [dims] = useState(() => () => backdrop.get());
  const [cuts] = useState(() => () => reducesMotion() && pulled.get() > 0);
  return {
    dims,
    cuts,
    card: {
      y: useTransform(pulled, (value) => look(value).y),
      scale: useTransform(pulled, (value) => look(value).scale),
      borderRadius: useTransform(pulled, (value) => look(value).radius),
      touchAction: 'none',
    },
    track: { x },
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
      if (!track.current) return;
      const steps = stepsOf(track.current);
      const move = gestures.dragEnd(offset, velocity, window.innerHeight);
      x.set(x.get() + ((move && steps[move]) ?? 0));
      settle(x);
      if (move !== 'close') settle(pulled);
    },
  };
}
