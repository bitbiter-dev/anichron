import { Eye } from 'lucide-react';
import { type ReactNode, useId } from 'react';
import { useTranslation } from 'react-i18next';
import type { HiddenMemory } from '../../api/hidden';
import { ConfirmDialog } from '../../shared/ui/ConfirmDialog';
import { EmptyList } from '../../shared/ui/EmptyList';
import { Failed, MoreFailed } from '../../shared/ui/Failed';
import { Leaving, LeavingItem, LeavingSection } from '../../shared/ui/Leaving';
import { ListTitle } from '../../shared/ui/ListTitle';
import { ListViewer, ViewerCaption } from '../../shared/ui/ListViewer';
import { GridSkeleton, MemoryGrid, MemoryTile } from '../../shared/ui/MemoryGrid';
import { SelectAllDialog } from '../../shared/ui/SelectAllDialog';
import { SelectControls, SelectedCount, SelectionBar } from '../../shared/ui/SelectControls';
import { Sentinel } from '../../shared/ui/Sentinel';
import { Skeleton } from '../../shared/ui/Skeleton';
import { captionOf, hiddenTileOf, monthFormat, type Section, takenFormat } from './hidden';
import { type HiddenScreen, useHidden } from './use-hidden';
import { loadedMotion } from '../../shared/ui/motion-classes';

export function HiddenPage() {
  const { t } = useTranslation();
  const screen = useHidden();
  return (
    <main aria-busy={screen.loading} className="flex flex-col gap-6 p-4">
      <ListTitle title={t('hidden.title')} about={t('hidden.about')} total={screen.total} />
      <SelectControls
        selecting={screen}
        available={screen.items.length > 0}
        loading={screen.loading}
        className="-mb-[calc(var(--select-row-height)+--spacing(6))]"
      />
      {screen.loading && <SectionSkeleton />}
      <Sections screen={screen} />
      <Sentinel key={screen.items.length} attach={screen.attach} />
      <MoreFailed paged={screen} message="hidden.failedMore" />
      {screen.failure && <Failed message={screen.failure} onRetry={screen.retry} />}
      <SelectionBar
        selecting={screen}
        label="hidden.unhideCount"
        onPress={screen.askUnhide(screen.select.selected)}
      />
      <SelectedCount selecting={screen} />
      <ConfirmDialog confirmation={screen.confirmation} variant="primary" />
      <SelectAllDialog selectAll={screen.selectAll} />
      <HiddenViewer screen={screen} />
    </main>
  );
}

function HiddenViewer({ screen }: { screen: HiddenScreen }) {
  const { t } = useTranslation();
  return (
    <ListViewer
      label={t('hidden.title')}
      screen={screen}
      title={(item) => {
        const caption = captionOf(item, new Date());
        return <ViewerCaption>{t(caption.key, caption.params)}</ViewerCaption>;
      }}
      action={(item) => ({
        icon: Eye,
        label: t('hidden.unhide'),
        onPress: () => {
          screen.unhide(item);
        },
      })}
    />
  );
}

function SectionSkeleton() {
  return (
    <div aria-hidden className="flex flex-col gap-2">
      <div className="flex min-h-(--select-row-height) items-center">
        <Skeleton className="h-4 w-24 rounded-full" />
      </div>
      <GridSkeleton />
    </div>
  );
}

function Sections({ screen }: { screen: HiddenScreen }) {
  if (screen.empty) return <EmptyList />;
  if (screen.sections.length === 0) return null;
  return (
    <Grids attach={screen.drag.attach}>
      {screen.sections.map((section) => (
        <SectionView key={section.id} section={section} screen={screen} />
      ))}
    </Grids>
  );
}

interface GridsProps {
  attach: (grids: HTMLElement | null) => () => void;
  children: ReactNode;
}

function Grids({ attach, children }: GridsProps) {
  return (
    <div ref={attach} className={`relative flex flex-col gap-6 ${loadedMotion}`}>
      <Leaving>{children}</Leaving>
    </div>
  );
}

interface SectionViewProps {
  section: Section;
  screen: HiddenScreen;
}

function SectionView({ section, screen }: SectionViewProps) {
  const { t } = useTranslation();
  const id = useId();
  return (
    <LeavingSection id={section.id} labelledBy={id} className="group flex flex-col gap-2">
      <h2
        id={id}
        className="flex items-center self-start font-semibold group-first:relative group-first:z-2 group-first:min-h-(--select-row-height)"
      >
        {t(section.heading.key, { ...section.heading, formatParams: monthFormat() })}
      </h2>
      <MemoryGrid>
        {section.items.map(({ item, index }) => (
          <LeavingItem key={item.memory.id} id={item.memory.id}>
            <Tile item={item} index={index} screen={screen} />
          </LeavingItem>
        ))}
      </MemoryGrid>
    </LeavingSection>
  );
}

interface TileProps {
  item: HiddenMemory;
  index: number;
  screen: HiddenScreen;
}

function Tile({ item, index, screen }: TileProps) {
  const { t } = useTranslation();
  const tile = hiddenTileOf(item);
  return (
    <MemoryTile
      selecting={screen}
      index={index}
      memory={item.memory}
      label={t(tile.label, {
        kind: t(tile.name),
        taken: tile.taken,
        formatParams: takenFormat(),
      })}
    />
  );
}
