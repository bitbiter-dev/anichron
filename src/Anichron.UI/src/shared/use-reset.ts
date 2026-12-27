import { useState } from 'react';

export function useReset(value: unknown, reset: () => void) {
  const [last, setLast] = useState(value);
  if (value === last) return;
  setLast(value);
  reset();
}
