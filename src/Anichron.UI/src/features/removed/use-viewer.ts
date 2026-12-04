import { useMemo } from 'react';
import { wantedOf } from '../../shared/browsing';
import { useBrowsing } from '../../shared/use-browsing';
import type { RemovedRow } from './removed';
import type { RemovedScreen } from './use-removed';

export function useViewer(screen: RemovedScreen, start: number) {
  const { rows } = screen;
  const browsing = useBrowsing(
    useMemo(() => rows.map(({ memory }) => memory), [rows]),
    start,
    screen.close,
    { keeps: wantedOf, onMove: screen.move },
  );
  const row = rows[browsing.index] as RemovedRow;

  return {
    browsing,
    caption: { path: row.memory.path, reason: row.reason },
    current: row.memory.id,
  };
}
