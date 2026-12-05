import { type ReactNode, useId } from 'react';
import { useTranslation } from 'react-i18next';
import type { HiddenMemory } from '../../api/hidden';
import { useBlurhash } from '../../shared/use-blurhash';
import { useSelectable } from '../../shared/use-selectable';
import { Blurhash } from '../../shared/ui/BlurhashCanvas';
import { Failed } from '../../shared/ui/Failed';
import { LiveBadge } from '../../shared/ui/LiveBadge';
import { ProxyImage } from '../../shared/ui/ProxyImage';
import { SelectAllDialog } from '../../shared/ui/SelectAllDialog';
import { SelectControls, SelectedCount, SelectionBar } from '../../shared/ui/SelectControls';
import { Sentinel } from '../../shared/ui/Sentinel';
import { Skeleton } from '../../shared/ui/Skeleton';
import { TickMark } from '../../shared/ui/TickMark';
import { monthFormat, type Section, takenFormat, tileOf } from './hidden';
import { HiddenViewer } from './HiddenViewer';
import { UnhideDialog } from './UnhideDialog';
import { type HiddenScreen, useHidden } from './use-hidden';

const grid = 'grid grid-cols-3 gap-1 sm:grid-cols-4 lg:grid-cols-6';

export function HiddenPage() {
  const { t } = useTranslation();
  const screen = useHidden();
  return (
    <main aria-busy={screen.loading} className="flex flex-col gap-6 p-4">
      {screen.loading && <GridSkeleton />}
      <Sections screen={screen} />
      <Sentinel key={screen.items.length} attach={screen.attach} />
      {screen.failure && <Failed message={screen.failure} onRetry={screen.retry} />}
      <SelectControls selecting={screen} available={screen.items.length > 0} />
      <SelectionBar
        selecting={screen}
        label={t('hidden.unhideCount', { count: screen.select.count })}
        onPress={screen.unhideSeveral.ask(screen.select.selected)}
      />
      <SelectedCount selecting={screen} />
      <UnhideDialog unhide={screen.unhideSeveral} />
      <SelectAllDialog selectAll={screen.selectAll} />
      <HiddenViewer screen={screen} />
    </main>
  );
}

function GridSkeleton() {
  return (
    <div aria-hidden className="flex flex-col gap-2">
      <Skeleton className="h-4 w-24 rounded-full" />
      <div className={grid}>
        {[0, 1, 2, 3, 4, 5].map((tile) => (
          <Skeleton key={tile} className="rounded-sm aspect-square" />
        ))}
      </div>
    </div>
  );
}

function Sections({ screen }: { screen: HiddenScreen }) {
  const { t } = useTranslation();
  if (screen.empty)
    return (
      <div className="flex flex-col gap-1">
        <p className="font-semibold">{t('hidden.empty')}</p>
        <p className="text-small text-fg-muted">{t('hidden.emptyHint')}</p>
      </div>
    );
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
    <div ref={attach} className="flex flex-col gap-6">
      {children}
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
    <section aria-labelledby={id} className="flex flex-col gap-2">
      <h2 id={id} className="font-semibold">
        {t(section.heading.key, { ...section.heading, formatParams: monthFormat() })}
      </h2>
      <ul className={grid}>
        {section.items.map(({ item, index }) => (
          <li key={item.memory.id}>
            <Tile item={item} index={index} screen={screen} />
          </li>
        ))}
      </ul>
    </section>
  );
}

interface TileProps {
  item: HiddenMemory;
  index: number;
  screen: HiddenScreen;
}

function Tile({ item: { memory }, index, screen }: TileProps) {
  const { t } = useTranslation();
  const { blurhash, onDecoded } = useBlurhash(memory);
  const tile = tileOf(memory);
  return (
    <div
      {...useSelectable(screen, index, memory.id, { label: {}, paintsWithMouse: true })}
      aria-label={t('hidden.memory', {
        kind: t(tile.name),
        taken: tile.taken,
        formatParams: takenFormat(),
      })}
      className="rounded-sm relative block aspect-square w-full cursor-default overflow-hidden bg-surface-raised outline-none select-none [-webkit-touch-callout:none] *:pointer-events-none focus-visible:focus-ring data-selecting:touch-pan-y"
    >
      {blurhash && <Blurhash {...blurhash} />}
      <ProxyImage
        src={memory.proxies.thumbnail}
        onDecoded={onDecoded}
        className="relative size-full object-cover"
      />
      {tile.live && <LiveBadge className="absolute top-1 right-1 size-5" />}
      {screen.select.selecting && (
        <TickMark
          overImage
          selected={screen.select.isSelected(index)}
          className="absolute top-1 left-1"
        />
      )}
    </div>
  );
}
