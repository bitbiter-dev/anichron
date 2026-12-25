import type { Client } from 'openapi-fetch';
import type { components } from '../generated/v1';
import type { Authorized } from '../session';
import type { AdminPaths } from './paths';

export type WorkSchedule = components['schemas']['WorkScheduleDto'];
export type WorkScheduleLine = components['schemas']['WorkScheduleLineDto'];

export interface WorkSchedules {
  list(signal?: AbortSignal): Promise<WorkSchedule[]>;
  setInterval(kind: WorkSchedule['kind'], intervalHours: number): Promise<WorkSchedule>;
}

export function createWorkSchedules(
  client: Client<AdminPaths>,
  authorized: Authorized,
): WorkSchedules {
  return {
    list: (signal) =>
      authorized((init) => client.GET('/api/v1/admin/work-schedules', { ...init, signal })),
    setInterval: (kind, intervalHours) =>
      authorized((init) =>
        client.PUT('/api/v1/admin/work-schedules/{kind}', {
          ...init,
          params: { path: { kind } },
          body: { intervalHours },
        }),
      ),
  };
}
