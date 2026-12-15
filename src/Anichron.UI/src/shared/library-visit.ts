import type { ApiClient } from '../api/client';
import type { LibraryList } from '../api/library';

export function visiting<Page>(
  api: ApiClient,
  list: LibraryList,
  page: (after: string | null, signal: AbortSignal) => Promise<Page>,
) {
  return async (after: string | null, signal: AbortSignal) => {
    const fetched = await page(after, signal);
    if (after === null) await api.library.visit(list).catch(() => undefined);
    return fetched;
  };
}
