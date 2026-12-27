import { fireEvent } from '@testing-library/react';
import { advance } from './time';

const untilClicked = 100;

function finger(pointerId: number) {
  return {
    pointerId,
    pointerType: 'touch',
    isPrimary: pointerId === 1,
    button: 0,
    width: 40,
    height: 40,
  };
}

export function touchWithoutClick(...targets: readonly Element[]) {
  targets.forEach((target, index) => {
    fireEvent.pointerDown(target, finger(index + 1));
  });
  return async (order: readonly Element[], heldMilliseconds = 0) => {
    await advance(heldMilliseconds);
    for (const target of order) {
      fireEvent.pointerUp(target, finger(targets.indexOf(target) + 1));
    }
    await advance(untilClicked);
  };
}
