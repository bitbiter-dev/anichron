import { ProxyImage } from './ProxyImage';

export interface FlashbackPicture {
  key: number | string;
  source: string | null;
  date: string;
  shown?: true;
}

interface FlashbackCardProps {
  name: string;
  spoken?: string;
  pictures: readonly FlashbackPicture[];
}

export function FlashbackCard({ name, spoken, pictures }: FlashbackCardProps) {
  return (
    <span className="flex flex-col gap-2">
      <span
        data-thumbnail
        className="relative block aspect-[4/5] overflow-hidden rounded-card bg-surface-raised group-focus-visible:focus-ring group-aria-busy:animate-skeleton"
      >
        {pictures.map(({ key, source, date, shown }) => (
          <span
            key={key}
            data-shown={shown}
            className="absolute inset-0 opacity-0 transition-opacity duration-(--duration-crossfade) data-shown:opacity-100"
          >
            <ProxyImage src={source} className="size-full object-cover" />
            <span className="absolute inset-x-0 bottom-0 h-1/3 photo-scrim" />
            <span
              aria-hidden
              className="absolute right-4 bottom-3 font-semibold photo-caption tabular-nums"
            >
              {date}
            </span>
          </span>
        ))}
        <span className="absolute inset-0 hidden rounded-card inset-ring-2 inset-ring-accent group-aria-busy:block" />
      </span>
      <span className="font-semibold">
        {name}
        <span className="sr-only">{spoken}</span>
      </span>
    </span>
  );
}
