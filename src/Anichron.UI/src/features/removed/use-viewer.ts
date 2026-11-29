import { useEffect } from 'react';
import { useBrowsing } from '../../shared/use-browsing';
import type { RemovedRow } from './removed';
import type { RemovedScreen } from './use-removed';

export function useViewer(screen: RemovedScreen, start: number) {
  const { rows, nearing } = screen;
  const browsing = useBrowsing(
    rows.map(({ memory }) => memory),
    start,
    screen.close,
  );
  const row = rows[browsing.index] as RemovedRow;

  useEffect(() => {
    nearing(browsing.index);
  });

  return {
    browsing,
    caption: { path: row.memory.path, reason: row.reason },
    current: row.memory.id,
  };
}
