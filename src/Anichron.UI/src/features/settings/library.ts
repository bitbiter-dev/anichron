import { queryOptions, useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { ApiClient } from '../../api/client';
import type { Cover, Shelf, Shelves } from '../../api/library';
import { blurhashOf } from '../../shared/blurhash';

export function libraryKey() {
  return ['library'] as const;
}

export function libraryQuery(api: ApiClient) {
  return queryOptions({
    queryKey: libraryKey(),
    queryFn: ({ signal }) => api.library.read(signal),
  });
}

function shelves() {
  return [
    { shelf: 'hidden', to: '/hidden', blurred: true },
    { shelf: 'removed', to: '/removed', blurred: false },
    { shelf: 'undated', to: '/undated', blurred: false },
  ] as const;
}

function layers() {
  return [
    'z-3',
    'z-2 translate-x-1 -translate-y-1 scale-95 opacity-85',
    'z-1 translate-x-2 -translate-y-2 scale-90 opacity-60',
  ] as const;
}

function coversOf(shelf: Shelf | undefined) {
  const covers: readonly (Cover | undefined)[] = shelf?.covers.length ? shelf.covers : [undefined];
  return covers.slice(0, layers().length).map((cover, at) => ({
    key: cover?.id ?? 'plain',
    layer: layers()[at] as string,
    thumbnail: cover?.thumbnail ?? null,
    hash: blurhashOf({ blurhash: cover?.blurhash ?? null, width: null, height: null }),
  }));
}

function imageStyles() {
  return 'size-full object-cover';
}

function labelOf(shown: Shelf | undefined) {
  if (!shown) return 'library.name';
  return shown.new ? 'library.stackNew' : 'library.stack';
}

function stackOf(
  { shelf, to, blurred }: ReturnType<typeof shelves>[number],
  loaded: Shelves | undefined,
) {
  const shown = loaded?.[shelf];
  const fresh = shown?.new ?? false;
  return {
    shelf,
    to,
    name: `library.${shelf}`,
    label: labelOf(shown),
    count: shown?.total ?? 0,
    counted: shown !== undefined,
    fresh,
    image: blurred ? `${imageStyles()} blur-md scale-125` : imageStyles(),
    covers: coversOf(shown),
  } as const;
}

export type LibraryStack = ReturnType<typeof stackOf>;

export function stacksOf(loaded: Shelves | undefined) {
  return shelves().map((shelf) => stackOf(shelf, loaded));
}

export function useLibraryStacks() {
  const { api } = useRouter().options.context;
  return stacksOf(useQuery(libraryQuery(api)).data);
}
