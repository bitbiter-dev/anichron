import { useMemo } from 'react';
import type { UndatedMemory } from '../../api/undated';
import { wantedOf } from '../../shared/browsing';
import { useBrowsing } from '../../shared/use-browsing';
import { modifiedOf } from './undated';
import type { UndatedScreen } from './use-undated';

export function useViewer(screen: UndatedScreen, start: number) {
  const { items } = screen;
  const browsing = useBrowsing(
    useMemo(() => items.map(({ memory }) => memory), [items]),
    start,
    screen.close,
    { keeps: wantedOf, onMove: screen.move },
  );
  const item = items[browsing.index] as UndatedMemory;

  return {
    browsing,
    caption: modifiedOf(item.modifiedAt),
    hide: () => {
      screen.hide(item);
    },
  };
}
