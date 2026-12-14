import { createOpenApiHttp } from 'openapi-msw';
import type { components, paths } from '../../api/generated/v1';
import { answerOf } from './answer';

type Schemas = components['schemas'];
type Shelf = Schemas['ShelfDto'];
type Library = Schemas['LibraryDto'];

const http = createOpenApiHttp<paths>();

export function cover(id: string, overrides: Partial<Schemas['ShelfCoverDto']> = {}) {
  return {
    id,
    mediaType: 'Image',
    thumbnail: `assets/${id}/proxies/thumbnail`,
    blurhash: null,
    ...overrides,
  } satisfies Schemas['ShelfCoverDto'];
}

export function shelf(total: number, overrides: Partial<Shelf> = {}): Shelf {
  return { total, covers: [], new: false, ...overrides };
}

export function library(overrides: Partial<Library> = {}): Library {
  return { hidden: shelf(0), removed: shelf(0), undated: shelf(0), ...overrides };
}

export function libraryAnswers(answer: () => Library | Response | Promise<Library | Response>) {
  return http.get('/api/v1/library', async ({ response }) => answerOf(response, await answer()));
}

export const emptyLibrary = () => libraryAnswers(() => library());

export function visitAnswers(
  sent: string[] = [],
  failed?: () => Response,
  answered: Promise<void> = Promise.resolve(),
) {
  return http.put('/api/v1/library/{list}/visit', async ({ params, response }) => {
    sent.push(params.list);
    await answered;
    return failed ? response.untyped(failed()) : response(204).empty();
  });
}
