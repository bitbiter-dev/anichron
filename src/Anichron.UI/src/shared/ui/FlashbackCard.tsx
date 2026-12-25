import { photoTint } from '../blurhash';
import { thumbnailOf } from '../pop';
import { ProxyImage } from './ProxyImage';
import type { Interaction } from './pinned';
import { focusVariant, pressVariant, tv } from './tv';

const frameStyles = tv({
  base: 'relative block aspect-[4/5] press-inner rounded-card bg-surface-raised data-busy:animate-skeleton',
  variants: { ...pressVariant, ...focusVariant },
});

export interface FlashbackPicture {
  key: number | string;
  source: string | null;
  blurhash?: string | null;
  date: string;
  shown?: true;
}

interface FlashbackCardProps {
  name: string;
  spoken?: string;
  pictures: readonly FlashbackPicture[];
  busy?: boolean;
  state?: Interaction;
  away?: boolean;
  landing?: boolean;
}

export function FlashbackCard({
  name,
  spoken,
  pictures,
  busy,
  state,
  away,
  landing,
}: FlashbackCardProps) {
  return (
    <span className="flex flex-col gap-2">
      <span
        data-thumbnail
        data-busy={busy || undefined}
        {...thumbnailOf(away, landing)}
        className={frameStyles(state)}
      >
        {pictures.map(({ key, source, blurhash, date, shown }) => (
          <span
            key={key}
            data-shown={shown}
            style={photoTint(blurhash)}
            className="photo-card absolute inset-0 overflow-hidden rounded-card opacity-0 transition-opacity duration-(--duration-crossfade) data-shown:opacity-100"
          >
            <ProxyImage src={source} className="size-full thumbnail-crop object-cover" />
            <span className="absolute inset-x-0 bottom-0 h-1/3 photo-scrim" />
            <span
              aria-hidden
              className="absolute right-4 bottom-3 font-semibold photo-caption tabular-nums"
            >
              {date}
            </span>
          </span>
        ))}
        {busy && (
          <span className="absolute inset-0 loading-outline rounded-card inset-ring-2 inset-ring-accent" />
        )}
      </span>
      <span className="relative font-semibold">
        {name}
        <span className="sr-only">{spoken}</span>
      </span>
    </span>
  );
}
