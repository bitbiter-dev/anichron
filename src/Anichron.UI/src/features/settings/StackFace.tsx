import type { LinkRenderProps } from 'react-aria-components';
import type { BlurhashPicture } from '../../shared/blurhash';
import { layerState, type StackedCover } from '../../shared/cover-layers';
import { Blurhash } from '../../shared/ui/BlurhashCanvas';
import { ProxyImage } from '../../shared/ui/ProxyImage';
import { focusVariant, tv } from '../../shared/ui/tv';

const coverLayer = tv({
  base: 'absolute inset-0 overflow-hidden rounded-field',
  variants: {
    empty: { true: 'shelf-well', false: 'bg-surface-raised ring-2 ring-surface' },
    ...focusVariant,
  },
});

const coverImage = tv({
  base: 'size-full object-cover',
  variants: { blurred: { true: 'blur-md scale-125' } },
});

interface StackCover extends StackedCover {
  thumbnail: string | null;
  hash: BlurhashPicture | null;
}

interface StackFaceProps {
  name: string;
  total: string | false;
  empty: boolean;
  covers: readonly StackCover[];
  blurred?: boolean;
  fresh?: boolean;
  state: Partial<LinkRenderProps>;
}

export function StackFace({ name, total, ...covers }: StackFaceProps) {
  return (
    <>
      <Covers {...covers} />
      <span className="flex flex-col">
        <span className="font-medium">{name}</span>{' '}
        <span className="text-small text-fg-muted tabular-nums">{total}</span>
      </span>
    </>
  );
}

type CoversProps = Omit<StackFaceProps, 'name' | 'total'>;

function Covers({ empty, covers, blurred, fresh, state }: CoversProps) {
  return (
    <span data-empty={empty || undefined} className="relative block aspect-square">
      {covers.map(({ layer, front, ...cover }) => (
        <span
          key={layer}
          className={coverLayer({ ...layerState(front, state), empty, class: layer })}
        >
          <CoverImage {...cover} className={coverImage({ blurred })} />
        </span>
      ))}
      {fresh && (
        <span
          aria-hidden
          className="absolute -top-1.25 -right-1.25 z-4 size-3 rounded-full badge"
        />
      )}
    </span>
  );
}

type CoverImageProps = Pick<StackCover, 'thumbnail' | 'hash'> & { className: string };

function CoverImage({ thumbnail, hash, className }: CoverImageProps) {
  if (thumbnail) return <ProxyImage src={thumbnail} className={className} />;
  return hash && <Blurhash {...hash} />;
}
