import { useQuery } from '@tanstack/react-query';
import { getRouteApi, useRouter } from '@tanstack/react-router';
import { useSignedInUser } from '../../../shared/use-user';
import { failureOf, userQuery } from './users';

export function useUserDetail() {
  const { api } = useRouter().options.context;
  const { id } = getRouteApi('/signed-in/shell/admin/admin/users/$id').useParams();
  const query = useQuery(userQuery(api, id));
  const viewerId = useSignedInUser().id;
  return {
    user: query.data,
    name: query.data?.username,
    own: id === viewerId,
    unknown: query.data === null,
    loading: query.isPending,
    failure: query.data ? undefined : failureOf(query, 'users.userFailed'),
    retry: () => void query.refetch(),
  };
}

export type UserDetailScreen = ReturnType<typeof useUserDetail>;
