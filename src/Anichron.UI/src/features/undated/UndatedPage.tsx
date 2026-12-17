import { EyeOff } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import type { UndatedMemory } from '../../api/undated';
import { EmptyList } from '../../shared/ui/EmptyList';
import { Failed, MoreFailed } from '../../shared/ui/Failed';
import { LeavingItem } from '../../shared/ui/Leaving';
import { ListTitle } from '../../shared/ui/ListTitle';
import { ListViewer, ViewerCaption } from '../../shared/ui/ListViewer';
import { GridSkeleton, MemoryGrid, MemoryTile } from '../../shared/ui/MemoryGrid';
import { SelectAllDialog } from '../../shared/ui/SelectAllDialog';
import { SelectControls, SelectedCount, SelectionBar } from '../../shared/ui/SelectControls';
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
      <SelectControls selecting={screen} available={screen.available} />
      <SelectionBar selecting={screen} label="undated.hideCount" onPress={screen.hideSelected} />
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
  if (screen.loading) return null;
  if (screen.empty) return <EmptyList />;
  return (
    <MemoryGrid attach={screen.drag.attach} className={loadedMotion}>
      {screen.items.map((item, index) => (
        <LeavingItem key={item.memory.id} id={item.memory.id}>
          <Tile item={item} index={index} screen={screen} />
        </LeavingItem>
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
