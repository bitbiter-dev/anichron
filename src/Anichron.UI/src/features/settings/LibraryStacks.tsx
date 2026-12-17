import type { LinkRenderProps } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { Blurhash } from '../../shared/ui/BlurhashCanvas';
import { ProxyImage } from '../../shared/ui/ProxyImage';
import { RouteLink } from '../../shared/ui/RouteLink';
import { focusVariant, tv } from '../../shared/ui/tv';
import { layerState, type LibraryStack, useLibraryStacks } from './library';

const coverLayer = tv({
  base: 'absolute inset-0 overflow-hidden rounded-field bg-surface-raised ring-2 ring-surface',
  variants: focusVariant,
});

const coverImage = tv({
  base: 'size-full object-cover',
  variants: { blurred: { true: 'blur-md scale-125' } },
});

export function LibraryStacks() {
  return (
    <ul className="grid grid-cols-3 gap-4 pr-2">
      {useLibraryStacks().map((stack) => (
        <li key={stack.shelf}>
          <StackLink stack={stack} />
        </li>
      ))}
    </ul>
  );
}

function StackLink({ stack }: { stack: LibraryStack }) {
  const { t } = useTranslation();
  const name = t(stack.name);
  return (
    <RouteLink
      to={stack.to}
      aria-label={t(stack.label, { name, count: stack.count })}
      look={() => 'flex w-full flex-col gap-2 outline-none'}
      face={(state) => (
        <>
          <Covers stack={stack} state={state} />
          <span className="flex flex-col">
            <span className="font-semibold">{name}</span>{' '}
            <span className="text-small text-fg-muted tabular-nums">
              {stack.counted && t('library.total', { total: stack.count })}
            </span>
          </span>
        </>
      )}
    />
  );
}

function Covers({ stack, state }: { stack: LibraryStack; state: LinkRenderProps }) {
  return (
    <span className="relative block aspect-square">
      {stack.covers.map(({ layer, front, ...cover }) => (
        <span key={layer} className={coverLayer({ ...layerState(front, state), class: layer })}>
          <CoverImage {...cover} className={coverImage({ blurred: stack.blurred })} />
        </span>
      ))}
      {stack.fresh && (
        <span
          aria-hidden
          className="absolute -top-1.25 -right-1.25 z-4 size-3 rounded-full badge"
        />
      )}
    </span>
  );
}

type CoverImageProps = Omit<LibraryStack['covers'][number], 'layer' | 'front'> & {
  className: string;
};

function CoverImage({ thumbnail, hash, className }: CoverImageProps) {
  if (thumbnail) return <ProxyImage src={thumbnail} className={className} />;
  return hash && <Blurhash {...hash} />;
}
