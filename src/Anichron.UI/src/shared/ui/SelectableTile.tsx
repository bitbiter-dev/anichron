import type { MemoryMedia } from '../../api/memories';
import { useBlurhash } from '../use-blurhash';
import { useSelectable } from '../use-selectable';
import type { Selecting } from '../use-selecting';
import { Blurhash } from './BlurhashCanvas';
import { LiveBadge } from './LiveBadge';
import { ProxyImage } from './ProxyImage';
import { TickMark } from './TickMark';

interface SelectableTileProps {
  selecting: Selecting;
  index: number;
  memory: MemoryMedia;
  label: string;
  live: boolean;
}

export function SelectableTile({ selecting, index, memory, label, live }: SelectableTileProps) {
  const { blurhash, onDecoded } = useBlurhash(memory);
  return (
    <div
      {...useSelectable(selecting, index, memory.id, { label: {}, paintsWithMouse: true })}
      aria-label={label}
      className="rounded-sm relative block aspect-square w-full cursor-default overflow-hidden bg-surface-raised outline-none select-none [-webkit-touch-callout:none] *:pointer-events-none focus-visible:focus-ring data-selecting:touch-pan-y"
    >
      {blurhash && <Blurhash {...blurhash} />}
      <ProxyImage
        src={memory.proxies.thumbnail}
        onDecoded={onDecoded}
        className="relative size-full object-cover"
      />
      {live && <LiveBadge className="absolute top-1 right-1 size-5" />}
      {selecting.select.selecting && (
        <TickMark
          overImage
          selected={selecting.select.isSelected(index)}
          className="absolute top-1 left-1"
        />
      )}
    </div>
  );
}
