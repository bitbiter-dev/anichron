import { useMemo } from 'react';
import type { HiddenMemory } from '../../api/hidden';
import { wantedOf } from '../../shared/browsing';
import { useBrowsing } from '../../shared/use-browsing';
import { hiddenAgo, takenFormat, takenOf } from './hidden';
import type { HiddenScreen } from './use-hidden';

export function useViewer(screen: HiddenScreen, start: number) {
  const { items } = screen;
  const browsing = useBrowsing(
    useMemo(() => items.map(({ memory }) => memory), [items]),
    start,
    screen.close,
    { keeps: wantedOf, onMove: screen.move },
  );
  const item = items[browsing.index] as HiddenMemory;
  const ago = hiddenAgo(item.hiddenAt, new Date());
  const taken = takenOf(item.memory);

  return {
    browsing,
    caption: {
      key: taken ? ('hidden.caption' as const) : ('hidden.captionUndated' as const),
      params: {
        taken,
        hidden: ago.value,
        formatParams: {
          ...takenFormat(),
          hidden: { range: ago.range, numeric: 'auto' },
        },
      },
    },
    unhide: () => {
      screen.unhide(item);
    },
  };
}
