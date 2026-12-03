import { createContext, useCallback, useContext, useSyncExternalStore } from 'react';
import { createChanges } from './listen';

export type TopBarSide = 'leading' | 'trailing';

export type TopBar = ReturnType<typeof createTopBar>;

export function createTopBar() {
  const changes = createChanges();
  const slots: Record<TopBarSide, HTMLElement | null> = { leading: null, trailing: null };
  let occupants = 0;

  const attach = (side: TopBarSide) => (slot: HTMLElement | null) => {
    slots[side] = slot;
    changes.notify();
  };

  function occupy(by: number) {
    occupants += by;
    changes.notify();
  }

  return {
    attachLeading: attach('leading'),
    attachTrailing: attach('trailing'),
    slot: (side: TopBarSide) => slots[side],
    backReplaced: () => occupants > 0,
    watch: changes.subscribe,
    occupy(side: TopBarSide, listener: () => void) {
      const leading = side === 'leading';
      const stop = changes.subscribe(listener);
      if (leading) occupy(1);
      return () => {
        stop();
        if (leading) occupy(-1);
      };
    },
  };
}

export const TopBarContext = createContext<TopBar | null>(null);

function useTopBar() {
  return useContext(TopBarContext) as TopBar;
}

export function useBackReplaced() {
  const bar = useTopBar();
  return useSyncExternalStore(bar.watch, bar.backReplaced);
}

export function useTopBarSlot(side: TopBarSide) {
  const bar = useTopBar();
  const subscribe = useCallback((listener: () => void) => bar.occupy(side, listener), [bar, side]);
  return useSyncExternalStore(subscribe, () => bar.slot(side));
}
