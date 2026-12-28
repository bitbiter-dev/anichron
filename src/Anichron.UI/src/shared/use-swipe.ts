import { animate, type PanInfo, useMotionValue, useTransform } from 'motion/react';
import { type RefObject, useState } from 'react';
import type { Dims, Gestures, Step } from './viewer';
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
      if (!track.current) return;
      const steps = stepsOf(track.current);
      const move = gestures.dragEnd(offset, velocity, window.innerHeight);
      x.set(x.get() + ((move && steps[move]) ?? 0));
      if (reducesMotion()) x.set(0);
      else void animate(x, 0);
      if (move !== 'close') void animate(pulled, 0);
    },
  };
}
