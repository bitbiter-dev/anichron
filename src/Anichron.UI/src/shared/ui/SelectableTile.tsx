import { mergeProps } from 'react-aria/mergeProps';
import { useFocusRing } from 'react-aria/useFocusRing';
import type { MemoryMedia } from '../../api/memories';
import { useBlurhash } from '../use-blurhash';
import { useSelectable } from '../use-selectable';
import type { Selecting } from '../use-selecting';
import { Blurhash } from './BlurhashCanvas';
import { LiveBadge } from './LiveBadge';
import { ProxyImage } from './ProxyImage';
import { TickMark } from './TickMark';
import { usePinned } from './pinned';
import { focusVariantOf, tv } from './tv';

const selectableTileStyles = tv({
  base: 'rounded-sm relative block aspect-square w-full cursor-default overflow-hidden bg-surface-raised *:pointer-events-none data-selecting:touch-pan-y',
  variants: focusVariantOf('focus-ring-photo'),
});

interface SelectableTileProps {
  selecting: Selecting;
  index: number;
  memory: MemoryMedia;
  label: string;
  live: boolean;
}

export function SelectableTile({ selecting, index, memory, label, live }: SelectableTileProps) {
  const { blurhash, onDecoded } = useBlurhash(memory);
  const pin = usePinned('tile');
  const { focusProps, ...focus } = useFocusRing();
  const selectable = useSelectable(selecting, index, memory.id, {
    label: {},
    paintsWithMouse: true,
  });
  return (
    <div
      {...mergeProps(selectable, focusProps)}
      aria-label={label}
      className={selectableTileStyles(pin(focus))}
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
