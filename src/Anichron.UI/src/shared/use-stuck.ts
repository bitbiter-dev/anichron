import { useState, useSyncExternalStore, type RefCallback } from 'react';
import { createChanges, listen } from './listen';

function createStuck() {
  const changes = createChanges();
  let stuck = false;
  const attach: RefCallback<HTMLElement> = (row) =>
    row
      ? listen(window, 'scroll', () => {
          stuck = row.getBoundingClientRect().top < parseFloat(getComputedStyle(row).top) + 1;
          changes.notify();
        })
      : undefined;
  return { stuck: () => stuck, subscribe: changes.subscribe, attach };
}

export function useStuck(sticky: boolean) {
  const [row] = useState(createStuck);
  const stuck = useSyncExternalStore(row.subscribe, row.stuck);
  return { stuck: (sticky && stuck) || undefined, attach: row.attach };
}
