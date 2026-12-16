import { useState } from 'react';

export function useHeld<T>(value: T | undefined) {
  const [held, setHeld] = useState(value);
  if (value !== undefined && value !== held) setHeld(value);
  return { isOpen: value !== undefined, shown: held };
}
