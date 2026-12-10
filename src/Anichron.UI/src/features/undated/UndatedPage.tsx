import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { UndatedMemory } from '../../api/undated';
import { Failed } from '../../shared/ui/Failed';
import { SelectAllDialog } from '../../shared/ui/SelectAllDialog';
import { SelectControls, SelectedCount, SelectionBar } from '../../shared/ui/SelectControls';
import { Sentinel } from '../../shared/ui/Sentinel';
import { Skeleton } from '../../shared/ui/Skeleton';
import { SelectableTile } from '../../shared/ui/SelectableTile';
import { modifiedOf, tileOf } from './undated';
import { UndatedViewer } from './UndatedViewer';
import { type UndatedScreen, useUndated } from './use-undated';

const grid = 'grid grid-cols-3 gap-1 sm:grid-cols-4 lg:grid-cols-6';

export function UndatedPage() {
  const { t } = useTranslation();
  const screen = useUndated();
  return (
    <main aria-busy={screen.loading} className="flex flex-col gap-6 p-4">
      {screen.loading && <GridSkeleton />}
      <Tiles screen={screen} />
      <Sentinel key={screen.items.length} attach={screen.attach} />
      {screen.failure && <Failed message={screen.failure} onRetry={screen.retry} />}
      <SelectControls selecting={screen} available={screen.available} />
      <SelectionBar
        selecting={screen}
        label={t('undated.hideCount', { count: screen.select.count })}
        onPress={screen.hideSelected}
      />
      <SelectedCount selecting={screen} />
      <SelectAllDialog selectAll={screen.selectAll} />
      <UndatedViewer screen={screen} />
    </main>
  );
}

function GridSkeleton() {
  return (
    <div aria-hidden className={grid}>
      {[0, 1, 2, 3, 4, 5].map((tile) => (
        <Skeleton key={tile} className="rounded-sm aspect-square" />
      ))}
    </div>
  );
}

function Tiles({ screen }: { screen: UndatedScreen }) {
  const { t } = useTranslation();
  if (screen.empty)
    return (
      <div className="flex flex-col gap-1">
        <p className="font-semibold">{t('undated.empty')}</p>
        <p className="text-small text-fg-muted">{t('undated.emptyHint')}</p>
      </div>
    );
  return (
    <Grid attach={screen.drag.attach}>
      {screen.items.map((item, index) => (
        <li key={item.memory.id}>
          <Tile item={item} index={index} screen={screen} />
        </li>
      ))}
    </Grid>
  );
}

interface GridProps {
  attach: (grid: HTMLElement | null) => () => void;
  children: ReactNode;
}

function Grid({ attach, children }: GridProps) {
  return (
    <ul ref={attach} className={grid}>
      {children}
    </ul>
  );
}

interface TileProps {
  item: UndatedMemory;
  index: number;
  screen: UndatedScreen;
}

function Tile({ item: { memory, modifiedAt }, index, screen }: TileProps) {
  const { t } = useTranslation();
  const tile = tileOf(memory);
  return (
    <SelectableTile
      selecting={screen}
      index={index}
      memory={memory}
      live={tile.live}
      label={t('undated.memory', { kind: t(tile.name), ...modifiedOf(modifiedAt) })}
    />
  );
}
