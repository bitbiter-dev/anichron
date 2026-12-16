import { fireEvent } from '@testing-library/react';

export function openMenu(target: Element, pointerType?: string) {
  const init = { bubbles: true, cancelable: true };
  return fireEvent(
    target,
    pointerType === undefined
      ? new MouseEvent('contextmenu', init)
      : new PointerEvent('contextmenu', { ...init, pointerType }),
  );
}
