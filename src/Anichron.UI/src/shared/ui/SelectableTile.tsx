import type { MemoryMedia } from '../../api/memories';
import { useSelectable } from '../use-selectable';
import type { Selecting } from '../use-selecting';
import { PhotoTile } from './PhotoTile';
import { TickMark } from './TickMark';

interface SelectableTileProps {
  selecting: Selecting;
  index: number;
  memory: MemoryMedia;
  label: string;
  live: boolean;
}

export function SelectableTile({ selecting, index, ...tile }: SelectableTileProps) {
  const press = useSelectable(selecting, index, tile.memory.id, {
    label: {},
    paintsWithMouse: true,
  });
  return (
    <PhotoTile {...tile} press={press}>
      {selecting.select.selecting && (
        <TickMark
          overImage
          selected={selecting.select.isSelected(index)}
          className="absolute top-1 left-1"
        />
      )}
    </PhotoTile>
  );
}
