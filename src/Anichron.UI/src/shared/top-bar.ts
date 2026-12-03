import { createContext, useCallback, useContext, useSyncExternalStore } from 'react';
import { createChanges } from './listen';

export type TopBarSide = 'leading' | 'trailing' | 'title';

export type TopBarStore = ReturnType<typeof createTopBar>;

export function createTopBar() {
  const changes = createChanges();
  const slots: Record<TopBarSide, HTMLElement | null> = {
    leading: null,
    trailing: null,
    title: null,
  };
  const occupants: Record<TopBarSide, number> = { leading: 0, trailing: 0, title: 0 };

  const attach = (side: TopBarSide) => (slot: HTMLElement | null) => {
    slots[side] = slot;
    changes.notify();
  };

  function count(side: TopBarSide, by: number) {
    occupants[side] += by;
    changes.notify();
  }

  return {
    attachLeading: attach('leading'),
    attachTrailing: attach('trailing'),
    attachTitle: attach('title'),
    slot: (side: TopBarSide) => slots[side],
    backReplaced: () => occupants.leading > 0,
    titleReplaced: () => occupants.title > 0,
    watch: changes.subscribe,
    occupy(side: TopBarSide, listener: () => void) {
      count(side, 1);
      const stop = changes.subscribe(listener);
      return () => {
        stop();
        count(side, -1);
      };
    },
  };
}

export const TopBarContext = createContext<TopBarStore | null>(null);

function useTopBar() {
  return useContext(TopBarContext) as TopBarStore;
}

export function useBackReplaced() {
  const bar = useTopBar();
  return useSyncExternalStore(bar.watch, bar.backReplaced);
}

export function useTitleReplaced() {
  const bar = useTopBar();
  return useSyncExternalStore(bar.watch, bar.titleReplaced);
}

export function useTopBarSlot(side: TopBarSide) {
  const bar = useTopBar();
  const subscribe = useCallback((listener: () => void) => bar.occupy(side, listener), [bar, side]);
  return useSyncExternalStore(subscribe, () => bar.slot(side));
}
