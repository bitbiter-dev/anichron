import { useState } from 'react';

export interface Shown {
  id: string;
  times: number;
}

export function useShown() {
  const [shown, setShown] = useState<Shown | null>(null);
  return {
    shown,
    show: (id: string) => {
      // Stryker disable next-line ArithmeticOperator
      setShown((last) => ({ id, times: (last?.times ?? 0) + 1 }));
    },
  };
}
