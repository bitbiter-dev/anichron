import { useState } from 'react';
import { useHeld } from './use-held';
import { useReset } from './use-reset';

export function whileOpen<Args extends unknown[], Result>(
  isOpen: boolean,
  act: (...args: Args) => Result,
) {
  return (...args: Args) => (isOpen ? act(...args) : undefined);
}

export function useDialog<Value>(closesWith?: boolean) {
  const [value, setValue] = useState<Value>();
  const close = () => {
    setValue(undefined);
  };
  useReset(closesWith, close);
  const { isOpen, shown } = useHeld(value);
  return {
    isOpen,
    shown,
    open: (opened: Value) => {
      setValue(opened);
    },
    close,
  };
}
