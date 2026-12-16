import { useState } from 'react';
import { listen } from '../../../shared/listen';
import { togglesCard } from './view';

export function useCard(shown: boolean) {
  const [open, setOpen] = useState(shown);
  const [card] = useState(
    () => (element: HTMLElement | null) =>
      element
        ? listen(element, 'click', ({ target }) => {
            setOpen((prev) => (togglesCard(target as Element, prev) ? !prev : prev));
          })
        : undefined,
  );
  return {
    card,
    open,
    toggle: () => {
      setOpen(!open);
    },
    close: () => {
      setOpen(false);
    },
  };
}
