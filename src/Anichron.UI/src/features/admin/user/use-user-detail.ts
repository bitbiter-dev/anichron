import { useQuery } from '@tanstack/react-query';
import { getRouteApi, useRouter } from '@tanstack/react-router';
import { loadFailure } from '../../../shared/failure';
import { useSignedInUser } from '../../../shared/use-user';
import { useConfigs } from '../use-configs';
import { foldersOf, holdingOf } from './owned';
import { failureOf, userQuery } from './users';

export function useUserDetail() {
  const { api } = useRouter().options.context;
  const { id } = getRouteApi('/signed-in/shell/admin/admin/users/$id').useParams();
  const query = useQuery(userQuery(api, id));
  const configs = useConfigs();
  const all = configs.data ?? [];
  const owned = all.filter((config) => config.ownerId === id);
  const viewerId = useSignedInUser().id;
  return {
    user: query.data,
    own: id === viewerId,
    unknown: query.data === null,
    loading: query.isPending,
    failure: query.data ? undefined : failureOf(query, 'users.userFailed'),
    retry: () => void query.refetch(),
    holding: configs.data && holdingOf(owned, all),
    storage: {
      ...foldersOf(owned),
      loading: configs.isPending,
      empty: configs.isSuccess && owned.length === 0,
      failure: loadFailure(configs.error, 'storage.failed'),
      retry: () => void configs.refetch(),
    },
  };
}

export type UserDetailScreen = ReturnType<typeof useUserDetail>;
export type StorageBand = UserDetailScreen['storage'];
export type Holding = ReturnType<typeof holdingOf>;
