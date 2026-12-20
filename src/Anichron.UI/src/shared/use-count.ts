import { useState } from 'react';

export function useCount() {
  const [count, setCount] = useState(0);
  return {
    count,
    next: () => {
      // Stryker disable next-line ArithmeticOperator
      setCount((last) => last + 1);
    },
  };
}
