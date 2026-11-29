import { fireEvent } from '@testing-library/react';
import { advance } from './time';

export async function drag(x: number, y: number, from: Element, stepMilliseconds = 16) {
  const at = (step: number) => ({
    clientX: 200 + x * step,
    clientY: 300 + y * step,
    pointerId: 1,
    isPrimary: true,
    button: 0,
  });
  fireEvent.pointerDown(from, at(0));
  for (const step of [0.5, 1]) {
    fireEvent.pointerMove(from, at(step));
    await advance(stepMilliseconds);
  }
  return async () => {
    fireEvent.pointerUp(from, at(1));
    await advance(2000);
  };
}

export async function swipe(x: number, y: number, from: Element, stepMilliseconds = 16) {
  const release = await drag(x, y, from, stepMilliseconds);
  await release();
}
