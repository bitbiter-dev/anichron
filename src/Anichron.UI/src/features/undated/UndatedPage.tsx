import { useTranslation } from 'react-i18next';
import type { UndatedMemory } from '../../api/undated';
import { EmptyList } from '../../shared/ui/EmptyList';
import { Failed, MoreFailed } from '../../shared/ui/Failed';
import { ListTitle } from '../../shared/ui/ListTitle';
import { ListViewer, ViewerCaption } from '../../shared/ui/ListViewer';
import { GridSkeleton, MemoryGrid } from '../../shared/ui/MemoryGrid';
import { OpeningTile } from '../../shared/ui/PhotoTile';
import { Sentinel } from '../../shared/ui/Sentinel';
import { tileOf } from '../../shared/memory-kinds';
import { loadedMotion } from '../../shared/ui/motion-classes';
import { modifiedOf } from './undated';
import { type UndatedScreen, useUndated } from './use-undated';

export function UndatedPage() {
  const { t } = useTranslation();
  const screen = useUndated();
  return (
    <main aria-busy={screen.loading} className="flex flex-col gap-6 p-4">
      <ListTitle title={t('undated.title')} about={t('undated.about')} total={screen.total} />
      {screen.loading && <GridSkeleton />}
      <Tiles screen={screen} />
      <Sentinel key={screen.items.length} attach={screen.attach} />
      <MoreFailed paged={screen} message="undated.failedMore" />
      {screen.failure && <Failed message={screen.failure} onRetry={screen.retry} />}
      <UndatedViewer screen={screen} />
    </main>
  );
}

function UndatedViewer({ screen }: { screen: UndatedScreen }) {
  const { t } = useTranslation();
  return (
    <ListViewer
      label={t('undated.title')}
      screen={screen}
      title={(item) => (
        <ViewerCaption>{t('undated.caption', modifiedOf(item.modifiedAt))}</ViewerCaption>
      )}
    />
  );
}

function Tiles({ screen }: { screen: UndatedScreen }) {
  if (screen.loading) return null;
  if (screen.empty) return <EmptyList />;
  return (
    <MemoryGrid className={loadedMotion}>
      {screen.items.map((item, index) => (
        <li key={item.memory.id}>
          <Tile
            item={item}
            open={() => {
              screen.open(index);
            }}
          />
        </li>
      ))}
    </MemoryGrid>
  );
}

interface TileProps {
  item: UndatedMemory;
  open: () => void;
}

function Tile({ item: { memory, modifiedAt }, open }: TileProps) {
  const { t } = useTranslation();
  return (
    <OpeningTile
      memory={memory}
      open={open}
      label={t('undated.memory', { kind: t(tileOf(memory).name), ...modifiedOf(modifiedAt) })}
    />
  );
}
