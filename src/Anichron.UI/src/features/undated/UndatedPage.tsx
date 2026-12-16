import { EyeOff } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import type { UndatedMemory } from '../../api/undated';
import { EmptyList } from '../../shared/ui/EmptyList';
import { Failed, MoreFailed } from '../../shared/ui/Failed';
import { ListTitle } from '../../shared/ui/ListTitle';
import { ListViewer, ViewerCaption } from '../../shared/ui/ListViewer';
import { GridSkeleton, MemoryGrid, MemoryTile } from '../../shared/ui/MemoryGrid';
import { SelectAllDialog } from '../../shared/ui/SelectAllDialog';
import { SelectControls, SelectedCount, SelectionBar } from '../../shared/ui/SelectControls';
import { Sentinel } from '../../shared/ui/Sentinel';
import { tileOf } from '../../shared/memory-kinds';
import { modifiedOf } from './undated';
import { type UndatedScreen, useUndated } from './use-undated';
import { loadedMotion } from '../../shared/ui/motion-classes';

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

function UndatedViewer({ screen }: { screen: UndatedScreen }) {
  const { t } = useTranslation();
  return (
    <ListViewer
      label={t('undated.title')}
      screen={screen}
      title={(item) => (
        <ViewerCaption>{t('undated.caption', modifiedOf(item.modifiedAt))}</ViewerCaption>
      )}
      action={(item) => ({
        icon: EyeOff,
        label: t('story.hide'),
        onPress: () => {
          screen.hide(item);
        },
      })}
    />
  );
}

function Tiles({ screen }: { screen: UndatedScreen }) {
  if (screen.empty) return <EmptyList />;
  return (
    <MemoryGrid attach={screen.drag.attach}>
      {screen.items.map((item, index) => (
        <li key={item.memory.id} className={loadedMotion}>
          <Tile item={item} index={index} screen={screen} />
        </li>
      ))}
    </MemoryGrid>
  );
}

interface TileProps {
  item: UndatedMemory;
  index: number;
  screen: UndatedScreen;
}

function Tile({ item: { memory, modifiedAt }, index, screen }: TileProps) {
  const { t } = useTranslation();
  return (
    <MemoryTile
      selecting={screen}
      index={index}
      memory={memory}
      label={t('undated.memory', { kind: t(tileOf(memory).name), ...modifiedOf(modifiedAt) })}
    />
  );
}
