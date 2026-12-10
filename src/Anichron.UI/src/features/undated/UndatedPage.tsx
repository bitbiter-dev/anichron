import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import type { UndatedMemory } from '../../api/undated';
import { useBlurhash } from '../../shared/use-blurhash';
import { Blurhash } from '../../shared/ui/BlurhashCanvas';
import { Failed } from '../../shared/ui/Failed';
import { LiveBadge } from '../../shared/ui/LiveBadge';
import { ProxyImage } from '../../shared/ui/ProxyImage';
import { Sentinel } from '../../shared/ui/Sentinel';
import { Skeleton } from '../../shared/ui/Skeleton';
import { modifiedOf, tileOf } from './undated';
import { UndatedViewer } from './UndatedViewer';
import { type UndatedScreen, useUndated } from './use-undated';

const grid = 'grid grid-cols-3 gap-1 sm:grid-cols-4 lg:grid-cols-6';

export function UndatedPage() {
  const screen = useUndated();
  return (
    <main aria-busy={screen.loading} className="flex flex-col gap-6 p-4">
      {screen.loading && <GridSkeleton />}
      <Tiles screen={screen} />
      <Sentinel key={screen.items.length} attach={screen.attach} />
      {screen.failure && <Failed message={screen.failure} onRetry={screen.retry} />}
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
    <ul className={grid}>
      {screen.items.map((item, index) => (
        <li key={item.memory.id}>
          <Tile
            item={item}
            onPress={() => {
              screen.open(index);
            }}
          />
        </li>
      ))}
    </ul>
  );
}

interface TileProps {
  item: UndatedMemory;
  onPress: () => void;
}

function Tile({ item: { memory, modifiedAt }, onPress }: TileProps) {
  const { t } = useTranslation();
  const { blurhash, onDecoded } = useBlurhash(memory);
  const tile = tileOf(memory);
  return (
    <Button
      onPress={onPress}
      aria-label={t('undated.memory', { kind: t(tile.name), ...modifiedOf(modifiedAt) })}
      className="rounded-sm relative block aspect-square w-full cursor-default overflow-hidden bg-surface-raised outline-none *:pointer-events-none focus-visible:focus-ring"
    >
      {blurhash && <Blurhash {...blurhash} />}
      <ProxyImage
        src={memory.proxies.thumbnail}
        onDecoded={onDecoded}
        className="relative size-full object-cover"
      />
      {tile.live && <LiveBadge className="absolute top-1 right-1 size-5" />}
    </Button>
  );
}
