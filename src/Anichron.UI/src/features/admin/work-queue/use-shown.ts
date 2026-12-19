import { useState } from 'react';
import { useCount } from '../../../shared/use-count';

export interface ShownItem {
  id: string | undefined;
  press: number;
}

export function useShown(initial: string | undefined) {
  const [id, setId] = useState(initial);
  const presses = useCount();
  return {
    shown: { id, press: presses.count },
    show: (shown: string) => {
      setId(shown);
      presses.next();
    },
  };
}
