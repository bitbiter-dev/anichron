import { useQuery } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import { usersQuery } from '../../../api/admin/users';
import { loadedFailure, loadFailure } from '../../../shared/failure';
import { useSignedInUser } from '../../../shared/use-user';
import { listed } from '../listed';
import { proxyDiskWarning } from '../proxy-disk';
import { countOf } from '../share';
import { useConfigs } from '../use-configs';
import { useWorkersQuery } from '../use-workers-query';
import { type Person, peopleOf, workerCountsOf } from './hub';
import { useAdminContext } from '../use-admin-context';

function tallyOf(t: TFunction, person: Person) {
  if (person.notCrawled > 0) {
    const notCrawled = t('admin.people.notCrawled', { count: person.notCrawled });
    return { alarm: true, shown: notCrawled, said: notCrawled };
  }
  return {
    alarm: false,
    shown: t('admin.count', { count: person.count }),
    said: t('storage.assetCount', { count: person.count }),
  };
}

function personOf(t: TFunction, person: Person) {
  const tally = tallyOf(t, person);
  return {
    ...person,
    tally,
    label: listed(t, [person.username, ...person.badges.map((badge) => t(badge)), tally.said]),
  };
}

export function useHub() {
  const { api } = useAdminContext();
  const users = useQuery(usersQuery(api.users));
  const configs = useConfigs();
  const workers = useWorkersQuery();
  const viewerId = useSignedInUser().id;
  const { t } = useTranslation();
  const reported = workers.data ?? [];
  const counts = workerCountsOf(reported);
  const loaded =
    users.data && configs.data ? { users: users.data, configs: configs.data } : undefined;
  return {
    loading: users.isPending || configs.isPending,
    library: loaded && countOf(loaded.configs),
    people: (loaded ? peopleOf(loaded.users, loaded.configs, viewerId) : []).map((person) =>
      personOf(t, person),
    ),
    failure: loadedFailure(users, 'users.failed') ?? loadedFailure(configs, 'storage.failed'),
    retry: () => {
      void users.refetch();
      void configs.refetch();
    },
    workers: {
      total: workers.data?.length,
      warning: proxyDiskWarning(t, reported),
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
