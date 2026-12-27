import { fireEvent } from '@testing-library/react';
import { advance } from './time';

const pressMilliseconds = 100;

const finger = { isPrimary: false, button: 0, pointerType: 'touch' };

interface Place {
  clientX: number;
  clientY: number;
}

export function secondFinger({ clientX, clientY }: Place, pointerId = 2) {
  const at = { ...finger, clientX, clientY, pointerId };
  return {
    down: (target: Element) => fireEvent.pointerDown(target, at),
    move: (to: Place) =>
      fireEvent.pointerMove(document.body, { ...at, clientX: to.clientX, clientY: to.clientY }),
    cancel: () => fireEvent.pointerCancel(document.body, at),
    lift: async (target: Element) => {
      fireEvent.pointerUp(target, at);
      await advance(pressMilliseconds);
    },
    tap: async (target: Element) => {
      fireEvent.pointerDown(target, at);
      fireEvent.pointerUp(target, at);
      await advance(pressMilliseconds);
    },
  };
}
