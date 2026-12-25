import { useQuery } from '@tanstack/react-query';
import { getRouteApi } from '@tanstack/react-router';
import { loadedFailure } from '../../../shared/failure';
import { useSignedInUser } from '../../../shared/use-user';
import { useConfigs } from '../use-configs';
import { foldersOf, holdingOf } from './owned';
import { userQuery } from './users';
import { useAdminContext } from '../use-admin-context';

export function useUserDetail() {
  const { api } = useAdminContext();
  const { id } = getRouteApi('/signed-in/shell/admin/admin/users/$id').useParams();
  const query = useQuery(userQuery(api, id));
  const configs = useConfigs();
  const owned = configs.data?.filter((config) => config.ownerId === id) ?? [];
  const viewerId = useSignedInUser().id;
  return {
    user: query.data,
    own: id === viewerId,
    unknown: query.data === null,
    loading: query.isPending,
    failure: loadedFailure(query, 'users.userFailed'),
    retry: () => void query.refetch(),
    holding: configs.data && holdingOf(owned, configs.data),
    storage: {
      ...foldersOf(owned),
      loading: configs.isPending,
      empty: configs.isSuccess && owned.length === 0,
      failure: loadedFailure(configs, 'storage.failed'),
      retry: () => void configs.refetch(),
    },
  };
}

export type UserDetailScreen = ReturnType<typeof useUserDetail>;
export type StorageBand = UserDetailScreen['storage'];
export type Holding = ReturnType<typeof holdingOf>;
