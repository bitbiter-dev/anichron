import { useState } from 'react';
import { useHeld } from './use-held';

export function whileOpen<Args extends unknown[], Result>(
  isOpen: boolean,
  act: (...args: Args) => Result,
) {
  return (...args: Args) => (isOpen ? act(...args) : undefined);
}

export function useDialog<Value>() {
  const [value, setValue] = useState<Value>();
  const { isOpen, shown } = useHeld(value);
  return {
    isOpen,
    shown,
    open: (opened: Value) => {
      setValue(opened);
    },
    close: () => {
      setValue(undefined);
    },
  };
}
