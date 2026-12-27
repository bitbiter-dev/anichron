import type { ReactNode } from 'react';
import { usePress } from 'react-aria/usePress';
import type { MemoryMedia } from '../../api/memories';
import { tileOf } from '../memory-kinds';
import type { Selecting } from '../use-selecting';
import { Leaving } from './Leaving';
import { PhotoTile } from './PhotoTile';
import { SelectableTile } from './SelectableTile';
import { Skeleton } from './Skeleton';

const grid = 'grid grid-cols-3 gap-1 sm:grid-cols-4 lg:grid-cols-6';

interface MemoryGridProps {
  className?: string;
  children: ReactNode;
}

export function MemoryGrid({ className = '', children }: MemoryGridProps) {
  return (
    <ul className={`relative ${grid} ${className}`}>
      <Leaving>{children}</Leaving>
    </ul>
  );
}

export function GridSkeleton() {
  return (
    <div aria-hidden className={grid}>
      {[0, 1, 2, 3, 4, 5].map((tile) => (
        <Skeleton key={tile} className="rounded-sm aspect-square" />
      ))}
    </div>
  );
}

interface MemoryTileProps {
  selecting: Selecting;
  index: number;
  memory: MemoryMedia;
  label: string;
}

export function MemoryTile({ memory, ...props }: MemoryTileProps) {
  return <SelectableTile {...props} memory={memory} live={tileOf(memory).live} />;
}

interface OpeningTileProps {
  memory: MemoryMedia;
  label: string;
  open: () => void;
}

export function OpeningTile({ memory, label, open }: OpeningTileProps) {
  const { pressProps } = usePress({ onPress: open });
  return (
    <PhotoTile
      press={{ ...pressProps, role: 'button', tabIndex: 0 }}
      memory={memory}
      label={label}
      live={tileOf(memory).live}
    />
  );
}
