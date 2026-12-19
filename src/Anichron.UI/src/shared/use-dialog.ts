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
  const [opening, setOpening] = useState(0);
  const { isOpen, shown } = useHeld(value);
  return {
    isOpen,
    shown,
    opening,
    open: (opened: Value) => {
      // Stryker disable next-line ArithmeticOperator
      setOpening(opening + 1);
      setValue(opened);
    },
    close: () => {
      setValue(undefined);
    },
  };
}
