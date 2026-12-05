import { useState } from 'react';

export interface ShownItem {
  id: string;
  press: number;
}

export function useShown() {
  const [shown, setShown] = useState<ShownItem | null>(null);
  return {
    shown,
    show: (id: string) => {
      // Stryker disable next-line ArithmeticOperator
      setShown((last) => ({ id, press: (last?.press ?? 0) + 1 }));
    },
  };
}
