import { useRef } from 'react';

export function usePointerPick() {
  const pointing = useRef(false);
  return {
    onPointerDownCapture: () => {
      pointing.current = true;
    },
    picked: (close: () => void) => () => {
      if (pointing.current) close();
      pointing.current = false;
    },
  };
}
