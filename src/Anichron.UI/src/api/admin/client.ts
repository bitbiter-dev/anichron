import type { Client } from 'openapi-fetch';
import type { Authorized } from '../session';
import type { AdminPaths } from './paths';
import { createStorageConfigs, type StorageConfigs } from './storage-configs';
import { createUsers, type Users } from './users';
import { createWorkers, type Workers } from './workers';
import { createWorkItems, type WorkItems } from './work-items';
import { createWorkSchedules, type WorkSchedules } from './work-schedules';

export interface AdminClient {
  workItems: WorkItems;
  storageConfigs: StorageConfigs;
  workers: Workers;
  workSchedules: WorkSchedules;
  users: Users;
}

export function createAdminClient(client: Client<AdminPaths>, authorized: Authorized): AdminClient {
  return {
    workItems: createWorkItems(client, authorized),
    storageConfigs: createStorageConfigs(client, authorized),
    workers: createWorkers(client, authorized),
    workSchedules: createWorkSchedules(client, authorized),
    users: createUsers(client, authorized),
  };
}
