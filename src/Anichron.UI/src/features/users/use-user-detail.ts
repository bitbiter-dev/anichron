import { useQuery } from '@tanstack/react-query';
import { getRouteApi, notFound, rootRouteId, useRouter } from '@tanstack/react-router';
import { failureOf, userQuery } from './users';

export function useUserDetail() {
  const { api } = useRouter().options.context;
  const { id } = getRouteApi('/signed-in/shell/admin/admin/users/$id').useParams();
  const query = useQuery(userQuery(api, id));
  if (query.data === null) throw notFound({ routeId: rootRouteId });
  return {
    user: query.data,
    name: query.data?.username,
    loading: query.isPending,
    failure: query.data ? undefined : failureOf(query, 'users.userFailed'),
    retry: () => void query.refetch(),
  };
}
