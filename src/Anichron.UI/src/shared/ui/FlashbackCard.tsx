import { ProxyImage } from './ProxyImage';
import { Ring } from './Ring';

export interface FlashbackPicture {
  key: number | string;
  source: string | null;
  date: string;
  shown?: true;
}

interface FlashbackCardProps {
  name: string;
  pictures: readonly FlashbackPicture[];
}

export function FlashbackCard({ name, pictures }: FlashbackCardProps) {
  return (
    <span className="flex flex-col gap-2">
      <span
        data-thumbnail
        className="relative block aspect-[4/5] overflow-hidden rounded-card bg-surface-raised outline-accent group-aria-busy:outline-2 group-aria-busy:-outline-offset-2"
      >
        {pictures.map(({ key, source, date, shown }) => (
          <span
            key={key}
            data-shown={shown}
            className="absolute inset-0 opacity-0 transition-opacity duration-(--duration-crossfade) data-shown:opacity-100"
          >
            <ProxyImage src={source} className="size-full object-cover" />
            <span className="absolute inset-x-0 bottom-0 h-1/3 photo-scrim" />
            <span className="absolute right-4 bottom-3 font-semibold photo-caption tabular-nums">
              {date}
            </span>
          </span>
        ))}
        <Ring className="inset-0 m-auto hidden size-8 group-aria-busy:block" />
      </span>
      <span className="font-semibold">{name}</span>
    </span>
  );
}
