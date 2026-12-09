import { getRouteApi } from '@tanstack/react-router';

export function useLink() {
  const linked = getRouteApi('/signed-in/shell/admin/admin/work-items').useLoaderData();
  return { item: linked?.item, failure: linked?.failure };
}
