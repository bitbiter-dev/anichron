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
  const down = (target: Element) => fireEvent.pointerDown(target, at);
  const lift = async (target: Element) => {
    fireEvent.pointerUp(target, at);
    await advance(pressMilliseconds);
  };
  return {
    down,
    lift,
    move: (to: Place) =>
      fireEvent.pointerMove(document.body, { ...at, clientX: to.clientX, clientY: to.clientY }),
    cancel: () => fireEvent.pointerCancel(document.body, at),
    tap: async (target: Element) => {
      down(target);
      await lift(target);
    },
  };
}
