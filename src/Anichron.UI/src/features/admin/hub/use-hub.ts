import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { usersQuery } from '../../../api/users';
import { workersQuery } from '../../../api/workers';
import { loadFailure } from '../../../shared/failure';
import { useSignedInUser } from '../../../shared/use-user';
import { countOf } from '../share';
import { useConfigs } from '../use-configs';
import { pollEvery } from '../work-queue/view';
import { peopleOf, workerCountsOf } from './hub';

export function useHub() {
  const { api } = useRouter().options.context;
  const users = useQuery(usersQuery(api.users));
  const configs = useConfigs();
  const workers = useQuery({ ...workersQuery(api.workers), refetchInterval: pollEvery() });
  const viewerId = useSignedInUser().id;
  const loaded =
    users.data && configs.data ? { users: users.data, configs: configs.data } : undefined;
  return {
    loading: users.isPending || configs.isPending,
    library: loaded && countOf(loaded.configs),
    people: loaded ? peopleOf(loaded.users, loaded.configs, viewerId) : [],
    failure:
      loadFailure(users.error, 'users.failed') ?? loadFailure(configs.error, 'storage.failed'),
    retry: () => {
      void users.refetch();
      void configs.refetch();
    },
    workers: {
      total: workers.data?.length,
      counts: workerCountsOf(workers.data ?? []),
      failure: loadFailure(workers.error, 'workItems.workers.failed'),
    },
  };
}

export type HubScreen = ReturnType<typeof useHub>;
