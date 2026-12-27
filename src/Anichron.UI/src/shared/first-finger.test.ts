import { fireEvent } from '@testing-library/react';
import { expect, it, vi } from 'vitest';
import { createFirstFinger } from './first-finger';
import { listen } from './listen';

function touching() {
  const finger = createFirstFinger();
  const pressed = vi.fn();
  const heard = vi.fn();
  const stops = [
    finger.attach(),
    listen(document.body, 'pointerdown', pressed),
    listen(window, 'pointermove', finger.own(heard)),
  ];
  return {
    pressed,
    heard,
    detach: stops[0] as () => void,
    stop: () => {
      for (const stop of stops) stop();
    },
  };
}

const press = (pointerId: number, isPrimary = false) =>
  fireEvent.pointerDown(document.body, { pointerId, isPrimary });
const move = (pointerId: number) => fireEvent.pointerMove(document.body, { pointerId });

it.each(['pointerUp', 'pointerCancel'] as const)(
  'keeps every other finger out until the first ends with %s',
  (end) => {
    const { pressed, heard, stop } = touching();
    press(1, true);
    press(2);
    move(2);
    fireEvent[end](document.body, { pointerId: 2 });
    press(3);
    expect(pressed).toHaveBeenCalledTimes(1);
    expect(heard).not.toHaveBeenCalled();
    move(1);
    expect(heard).toHaveBeenCalledTimes(1);

    fireEvent[end](document.body, { pointerId: 1 });
    press(4);
    move(4);

    expect(pressed).toHaveBeenCalledTimes(2);
    expect(heard).toHaveBeenCalledTimes(2);
    stop();
  },
);

it('takes a new primary pointer as the first when the lift of the last one never came', () => {
  const { pressed, heard, stop } = touching();
  press(1, true);

  press(2, true);
  move(1);
  move(2);

  expect(pressed).toHaveBeenCalledTimes(2);
  expect(heard).toHaveBeenCalledTimes(1);
  stop();
});

it('lets every finger through once detached', () => {
  const { pressed, detach, stop } = touching();
  press(1, true);

  detach();
  press(2);

  expect(pressed).toHaveBeenCalledTimes(2);
  stop();
});
