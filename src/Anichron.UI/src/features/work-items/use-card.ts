import { useState } from 'react';
import { listen } from '../../shared/listen';
import { togglesCard } from './view';

export function useCard() {
  const [open, setOpen] = useState(false);
  return {
    card: (element: HTMLElement | null) =>
      element
        ? listen(element, 'click', ({ target }) => {
            if (togglesCard(target as Element, open)) setOpen(!open);
          })
        : undefined,
    open,
    toggle: () => {
      setOpen(!open);
    },
    close: () => {
      setOpen(false);
    },
  };
}
