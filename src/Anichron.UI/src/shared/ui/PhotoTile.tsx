import type { HTMLAttributes, ReactNode } from 'react';
import { mergeProps } from 'react-aria/mergeProps';
import { useFocusRing } from 'react-aria/useFocusRing';
import type { MemoryMedia } from '../../api/memories';
import { useBlurhash } from '../use-blurhash';
import { Blurhash } from './BlurhashCanvas';
import { LiveBadge } from './LiveBadge';
import { ProxyImage } from './ProxyImage';
import { usePinned } from './pinned';
import { focusVariantOf, tv } from './tv';

const photoTileStyles = tv({
  base: 'rounded-sm relative block aspect-square w-full cursor-default overflow-hidden bg-surface-raised *:pointer-events-none data-selecting:touch-pan-y data-selecting:scroll-mt-(--below-select-row)',
  variants: focusVariantOf('focus-ring-photo'),
});

interface PhotoTileProps {
  press: HTMLAttributes<HTMLElement>;
  memory: MemoryMedia;
  label: string;
  live: boolean;
  children?: ReactNode;
}

export function PhotoTile({ press, memory, label, live, children }: PhotoTileProps) {
  const { blurhash, onDecoded } = useBlurhash(memory);
  const pin = usePinned('tile');
  const { focusProps, ...focus } = useFocusRing();
  return (
    <div
      {...mergeProps(press, focusProps)}
      aria-label={label}
      className={photoTileStyles(pin(focus))}
    >
      {blurhash && <Blurhash {...blurhash} />}
      <ProxyImage
        src={memory.proxies.thumbnail}
        onDecoded={onDecoded}
        className="relative size-full object-cover"
      />
      {live && <LiveBadge className="absolute top-1 right-1 size-5" />}
      {children}
    </div>
  );
}
