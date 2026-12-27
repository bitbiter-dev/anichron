import { queryOptions, useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { ApiClient } from '../../api/client';
import type { Cover, Shelf, Shelves } from '../../api/library';
import { blurhashOf } from '../../shared/blurhash';
import { type StackDepth, stackDepths } from '../../shared/stack-depths';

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

function coverAt(depth: StackDepth, cover: Cover | undefined) {
  return {
    depth,
    thumbnail: cover?.thumbnail ?? null,
    hash: blurhashOf({ blurhash: cover?.blurhash ?? null, width: null, height: null }),
  };
}

function coversOf(shelf: Shelf | undefined) {
  const [front, ...behind] = stackDepths();
  return [
    coverAt(front, shelf?.covers[front]),
    ...behind.flatMap((depth) => {
      const cover = shelf?.covers[depth];
      return cover ? [coverAt(depth, cover)] : [];
    }),
  ];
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
    empty: shown?.total === 0,
    fresh,
    blurred,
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
