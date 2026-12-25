import type { AdminUser } from '../../../api/admin/users';
import type { StorageConfig } from '../../../api/admin/storage-configs';
import type { Worker } from '../../../api/admin/workers';
import { badgesOf } from '../user/users';
import { stateOf, workerStates } from '../work-queue/worker-state';
import { countOf, shareOf, unservedOf } from '../share';

export function peopleOf(
  users: readonly AdminUser[],
  configs: readonly StorageConfig[],
  viewerId: string,
) {
  const total = countOf(configs);
  return users.map((user) => {
    const owned = configs.filter((config) => config.ownerId === user.id);
    const count = countOf(owned);
    return {
      id: user.id,
      username: user.username,
      badges: badgesOf(user, user.id === viewerId),
      count,
      share: shareOf(count, total),
      resting: user.isDisabled,
      notCrawled: owned.filter(unservedOf).length,
    };
  });
}

export type Person = ReturnType<typeof peopleOf>[number];

export function workerCountsOf(workers: readonly Worker[]) {
  return workerStates()
    .map((state) => ({
      state,
      count: workers.filter((worker) => stateOf(worker) === state).length,
    }))
    .filter(({ count }) => count > 0);
}
