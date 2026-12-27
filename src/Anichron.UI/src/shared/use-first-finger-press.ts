import type { PointerEvent, PointerEventHandler } from 'react';
import { usePress } from 'react-aria/usePress';

export function useFirstFingerPress() {
  const { pressProps, isPressed } = usePress({});
  const press = pressProps.onPointerDown as PointerEventHandler;
  return {
    isPressed,
    pressProps: {
      ...pressProps,
      onPointerDown: (event: PointerEvent) => {
        if (event.isPrimary) press(event);
      },
    },
  };
}
