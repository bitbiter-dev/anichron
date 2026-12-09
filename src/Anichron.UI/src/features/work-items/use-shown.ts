import { useState } from 'react';

export interface ShownItem {
  id: string;
  press: number;
}

export function useShown(initial: string | undefined) {
  const [shown, setShown] = useState<ShownItem | null>(initial ? { id: initial, press: 1 } : null);
  return {
    shown,
    show: (id: string) => {
      // Stryker disable next-line ArithmeticOperator
      setShown((last) => ({ id, press: (last?.press ?? 0) + 1 }));
    },
  };
}
