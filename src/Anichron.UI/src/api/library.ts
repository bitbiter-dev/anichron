import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import { proxyUrl } from './memories';
import { type Authorized, noContent } from './session';

type ShelfDto = components['schemas']['ShelfDto'];

export type LibraryList = components['schemas']['LibraryList'];

export interface Cover {
  id: string;
  mediaType: string;
  thumbnail: string | null;
  blurhash: string | null;
}

export interface Shelf {
  total: number;
  covers: Cover[];
  new: boolean;
}

export interface Shelves {
  hidden: Shelf;
  removed: Shelf;
  undated: Shelf;
}

export interface Library {
  read(signal?: AbortSignal): Promise<Shelves>;
  visit(list: LibraryList): Promise<true>;
}

function shelfOf({ total, covers, new: isNew }: ShelfDto): Shelf {
  return {
    total,
    covers: covers.map((cover) => ({ ...cover, thumbnail: proxyUrl(cover.thumbnail) })),
    new: isNew,
  };
}

export function createLibrary(client: Client<paths>, authorized: Authorized): Library {
  return {
    async read(signal) {
      const { hidden, removed, undated } = await authorized((init) =>
        client.GET('/api/v1/library', { ...init, signal }),
      );
      return { hidden: shelfOf(hidden), removed: shelfOf(removed), undated: shelfOf(undated) };
    },
    visit(list) {
      return authorized((init) =>
        noContent(
          client.PUT('/api/v1/library/{list}/visit', { ...init, params: { path: { list } } }),
        ),
      );
    },
  };
}
