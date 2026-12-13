import type { MemoryOf, ShowMemories } from './memories';
import type { Authorized, Call } from './session';

export interface KeysetPage<Item> {
  items: Item[];
  next: string | null;
  total: number;
}

export type KeysetFetch<Item> = (
  after: string | null,
  signal?: AbortSignal,
) => Promise<KeysetPage<Item>>;

interface Init {
  headers: { Authorization: string };
  signal?: AbortSignal;
}

export function keysetPage<Dto, Item>(
  authorized: Authorized,
  show: ShowMemories,
  get: (init: Init, query: { after?: string }) => Promise<Call<KeysetPage<Dto>>>,
  map: (items: Dto[], memoryOf: MemoryOf) => Item[],
): KeysetFetch<Item> {
  return async (after, signal) => {
    const page = await authorized((init) =>
      get({ ...init, signal }, { after: after ?? undefined }),
    );
    return show((memoryOf) => ({
      items: map(page.items, memoryOf),
      next: page.next,
      total: page.total,
    }));
  };
}
