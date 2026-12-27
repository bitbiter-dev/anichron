import { Film, Trash2 } from 'lucide-react';
import { type ReactNode, useId } from 'react';
import { mergeProps } from 'react-aria/mergeProps';
import { useFocusRing } from 'react-aria/useFocusRing';
import { useTranslation } from 'react-i18next';
import { useBlurhash } from '../../shared/use-blurhash';
import { Blurhash } from '../../shared/ui/BlurhashCanvas';
import { useSelectable } from '../../shared/use-selectable';
import { ConfirmDialog } from '../../shared/ui/ConfirmDialog';
import { EmptyList } from '../../shared/ui/EmptyList';
import { Failed, MoreFailed } from '../../shared/ui/Failed';
import { Leaving, LeavingItem } from '../../shared/ui/Leaving';
import { ListTitle } from '../../shared/ui/ListTitle';
import { ListViewer } from '../../shared/ui/ListViewer';
import { LiveBadge } from '../../shared/ui/LiveBadge';
import { ProxyImage } from '../../shared/ui/ProxyImage';
import { SelectAllDialog } from '../../shared/ui/SelectAllDialog';
import { SelectControls, SelectedCount, SelectionBar } from '../../shared/ui/SelectControls';
import { Sentinel } from '../../shared/ui/Sentinel';
import { Skeleton } from '../../shared/ui/Skeleton';
import { TickMark } from '../../shared/ui/TickMark';
import { reasonOf, type RemovedRow } from './removed';
import { type RemovedScreen, useRemoved } from './use-removed';
import { loadedMotion } from '../../shared/ui/motion-classes';
import { focusVariant, tv } from '../../shared/ui/tv';

export function RemovedPage() {
  const { t } = useTranslation();
  const screen = useRemoved();
  return (
    <main aria-busy={screen.loading} className="flex flex-col gap-2 p-4">
      <ListTitle title={t('removed.title')} about={t('removed.about')} total={screen.total} />
      <SelectControls
        selecting={screen}
        available={screen.rows.length > 0}
        loading={screen.loading}
      />
      {screen.loading && <RowSkeletons count={6} />}
      <Rows screen={screen} />
      {screen.loadingMore && <RowSkeletons count={1} />}
      <Sentinel key={screen.rows.length} attach={screen.attach} />
      <MoreFailed paged={screen} message="removed.failedMore" className="py-2" />
      {screen.failure && <Failed message={screen.failure} onRetry={screen.retry} />}
      <SelectionBar
        selecting={screen}
        label="removed.forgetCount"
        onPress={screen.forget.ask(screen.select.selected)}
      />
      <SelectedCount selecting={screen} />
      <PageDialog screen={screen} />
      <SelectAllDialog selectAll={screen.selectAll} />
      <RemovedViewer screen={screen} />
    </main>
  );
}

function RemovedViewer({ screen }: { screen: RemovedScreen }) {
  const { t } = useTranslation();
  return (
    <ListViewer
      label={t('removed.title')}
      screen={screen}
      title={(memory) => <Caption path={memory.path} reason={reasonOf(memory)} />}
      action={({ id }) => ({
        icon: Trash2,
        label: t('removed.forget'),
        onPress: screen.forget.ask([id]),
      })}
    >
      <ConfirmDialog confirmation={screen.forget.confirmation} />
    </ListViewer>
  );
}

function Caption({ path, reason }: { path: string; reason: ReturnType<typeof reasonOf> }) {
  const { t } = useTranslation();
  return (
    <p className="flex min-h-11 w-full flex-col justify-center text-small font-semibold">
      <span className="block truncate">{path}</span>
      <span className="block font-normal">{t(reason.key)}</span>
      <span className="block font-normal">{t(reason.when.key, reason.when)}</span>
    </p>
  );
}

function RowSkeletons({ count }: { count: number }) {
  return Array.from({ length: count }, (_, index) => (
    <div key={index} aria-hidden className="flex items-center gap-3 py-1">
      <Skeleton className="rounded-sm size-14 shrink-0" />
      <div className="flex flex-1 flex-col gap-2">
        <Skeleton className="h-4 w-40 rounded-full" />
        <Skeleton className="h-3 w-48 rounded-full" />
        <Skeleton className="h-3 w-36 rounded-full" />
      </div>
    </div>
  ));
}

function Rows({ screen }: { screen: RemovedScreen }) {
  if (screen.empty) return <EmptyList />;
  if (screen.rows.length === 0) return null;
  return (
    <RowList attach={screen.drag.attach}>
      {screen.rows.map((row, index) => (
        <LeavingItem key={row.memory.id} id={row.memory.id}>
          <RowView screen={screen} row={row} index={index} />
        </LeavingItem>
      ))}
    </RowList>
  );
}

interface RowListProps {
  attach: (list: HTMLElement | null) => () => void;
  children: ReactNode;
}

function RowList({ attach, children }: RowListProps) {
  return (
    <ul ref={attach} className={`relative flex flex-col ${loadedMotion}`}>
      <Leaving>{children}</Leaving>
    </ul>
  );
}

interface RowViewProps {
  screen: RemovedScreen;
  row: RemovedRow;
  index: number;
}

const rowViewStyles = tv({
  base: 'rounded-sm flex w-full cursor-default items-center gap-3 py-1 text-left data-selecting:touch-pan-y data-selecting:scroll-mt-(--below-select-row)',
  variants: focusVariant,
});

function RowView({ screen, row, index }: RowViewProps) {
  const { t } = useTranslation();
  const nameId = useId();
  const { focusProps, ...ring } = useFocusRing();
  const selectable = useSelectable(screen, index, row.memory.id, {
    label: { 'aria-labelledby': nameId },
    paintsWithMouse: false,
  });
  return (
    <div {...mergeProps(selectable, focusProps)} className={rowViewStyles(ring)}>
      {screen.select.selecting && <Tick screen={screen} index={index} />}
      <Tile row={row} />
      <span className="flex min-w-0 flex-col">
        <span id={nameId} className="truncate font-semibold">
          {row.name}
        </span>
        <span className="truncate text-small text-fg-muted">{t(row.reason.key)}</span>
        <span className="truncate text-small text-fg-muted">
          {t(row.reason.when.key, row.reason.when)}
        </span>
      </span>
    </div>
  );
}

function Tick({ screen, index }: { screen: RemovedScreen; index: number }) {
  const selected = screen.select.isSelected(index);
  return (
    <span
      aria-hidden
      onPointerDown={screen.drag.handle(index)}
      className="flex size-11 shrink-0 touch-none items-center justify-center"
    >
      <TickMark selected={selected} />
    </span>
  );
}

function PageDialog({ screen }: { screen: RemovedScreen }) {
  return screen.opened === null && <ConfirmDialog confirmation={screen.forget.confirmation} />;
}

function Tile({ row }: { row: RemovedRow }) {
  const { t } = useTranslation();
  return (
    <span
      role="img"
      aria-label={t(row.kind)}
      className="rounded-sm relative flex size-14 shrink-0 items-center justify-center overflow-hidden bg-surface-raised"
    >
      {row.glyph ? <Film aria-hidden className="size-6 text-fg-muted" /> : <Thumbnail row={row} />}
      {row.live && <LiveBadge className="absolute top-0.5 right-0.5 size-4" />}
    </span>
  );
}

function Thumbnail({ row: { memory } }: { row: RemovedRow }) {
  const { blurhash, onDecoded } = useBlurhash(memory);
  return (
    <>
      {blurhash && <Blurhash {...blurhash} />}
      <ProxyImage
        src={memory.proxies.thumbnail}
        onDecoded={onDecoded}
        className="relative size-full object-cover"
      />
    </>
  );
}
