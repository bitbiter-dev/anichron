import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import type { Authorized } from './session';

export type WorkSchedule = components['schemas']['WorkScheduleDto'];
export type WorkScheduleLine = components['schemas']['WorkScheduleLineDto'];

export interface WorkSchedules {
  list(signal?: AbortSignal): Promise<WorkSchedule[]>;
}

export function createWorkSchedules(client: Client<paths>, authorized: Authorized): WorkSchedules {
  return {
    list: (signal) =>
      authorized((init) => client.GET('/api/v1/admin/work-schedules', { ...init, signal })),
  };
}
