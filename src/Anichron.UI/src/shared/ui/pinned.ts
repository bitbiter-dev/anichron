import { createContext, useContext } from 'react';

export type Pin = 'focus' | 'hover' | 'press';

export type Part =
  | 'button'
  | 'close'
  | 'thumbnail'
  | 'segment'
  | 'select-row'
  | 'input'
  | 'step'
  | 'select-trigger'
  | 'option'
  | 'swipe-action'
  | 'switch'
  | 'tile'
  | 'info'
  | 'slider-thumb'
  | 'toast';

export interface PinTarget {
  part: Part;
  id?: string;
  pin: Pin;
}

export const PinnedContext = createContext<PinTarget | null>(null);

export interface Interaction {
  isPressed: boolean;
  isFocusVisible: boolean;
}

export function pins() {
  return {
    focus: { isFocused: true, isFocusVisible: true },
    hover: { isHovered: true },
    press: { isHovered: true, isPressed: true, isFocused: true },
  };
}

export function usePinned(part: Part, id?: string) {
  const pinned = useContext(PinnedContext);
  const state = pinned?.part === part && pinned.id === id ? pins()[pinned.pin] : undefined;
  return <S extends object>(real: S): S => ({ ...real, ...state });
}
