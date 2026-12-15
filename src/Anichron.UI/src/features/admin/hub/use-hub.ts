import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import { usersQuery } from '../../../api/users';
import { workersQuery } from '../../../api/workers';
import { loadFailure } from '../../../shared/failure';
import { useSignedInUser } from '../../../shared/use-user';
import { countOf } from '../share';
import { useConfigs } from '../use-configs';
import { pollEvery } from '../work-queue/view';
import { type Person, peopleOf, workerCountsOf } from './hub';

function listed(t: TFunction, parts: string[]) {
  return t('admin.listed', { parts, formatParams: { parts: { type: 'unit', style: 'short' } } });
}

function personLabel(t: TFunction, person: Person) {
  const count =
    person.notCrawled > 0
      ? t('admin.people.notCrawled', { count: person.notCrawled })
      : t('storage.assetCount', { count: person.count });
  return listed(t, [person.username, ...person.badges.map((badge) => t(badge)), count]);
}

export function useHub() {
  const { api } = useRouter().options.context;
  const users = useQuery(usersQuery(api.users));
  const configs = useConfigs();
  const workers = useQuery({ ...workersQuery(api.workers), refetchInterval: pollEvery() });
  const viewerId = useSignedInUser().id;
  const { t } = useTranslation();
  const counts = workerCountsOf(workers.data ?? []);
  const loaded =
    users.data && configs.data ? { users: users.data, configs: configs.data } : undefined;
  return {
    loading: users.isPending || configs.isPending,
    library: loaded && countOf(loaded.configs),
    people: (loaded ? peopleOf(loaded.users, loaded.configs, viewerId) : []).map((person) => ({
      ...person,
      label: personLabel(t, person),
    })),
    failure:
      loadFailure(users.error, 'users.failed') ?? loadFailure(configs.error, 'storage.failed'),
    retry: () => {
      void users.refetch();
      void configs.refetch();
    },
    workers: {
      total: workers.data?.length,
      counts,
      label: listed(t, [
        t('workItems.title'),
        ...counts.map(({ state, count }) => t(`workItems.workers.counts.${state}`, { count })),
      ]),
      failure: loadFailure(workers.error, 'workItems.workers.failed'),
    },
  };
}

export type HubScreen = ReturnType<typeof useHub>;
export type HubPerson = HubScreen['people'][number];
