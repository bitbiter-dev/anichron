import { useEffect } from 'react';
import type { HiddenMemory } from '../../api/hidden';
import { useBrowsing } from '../../shared/use-browsing';
import { hiddenAgo, takenFormat, takenOf } from './hidden';
import type { HiddenScreen } from './use-hidden';

export function useViewer(screen: HiddenScreen, start: number) {
  const { items, nearing } = screen;
  const browsing = useBrowsing(
    items.map(({ memory }) => memory),
    start,
    screen.close,
  );
  const item = items[browsing.index] as HiddenMemory;
  const ago = hiddenAgo(item.hiddenAt, new Date());

  useEffect(() => {
    nearing(browsing.index);
  });

  return {
    browsing,
    caption: {
      taken: takenOf(item.memory),
      hidden: ago.value,
      formatParams: {
        ...takenFormat(),
        hidden: { range: ago.range, numeric: 'auto' },
      },
    },
    unhide: () => {
      screen.unhide(item);
    },
  };
}
