import type { ReactNode } from 'react';
import type { MemoryMedia } from '../../api/memories';
import { tileOf } from '../memory-kinds';
import type { Selecting } from '../use-selecting';
import { Leaving } from './Leaving';
import { SelectableTile } from './SelectableTile';
import { Skeleton } from './Skeleton';

const grid = 'grid grid-cols-3 gap-1 sm:grid-cols-4 lg:grid-cols-6';

interface MemoryGridProps {
  attach?: (grid: HTMLElement | null) => () => void;
  className?: string;
  children: ReactNode;
}

export function MemoryGrid({ attach, className = '', children }: MemoryGridProps) {
  return (
    <ul ref={attach} className={`relative ${grid} ${className}`}>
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
