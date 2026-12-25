import { queryOptions } from '@tanstack/react-query';
import type { Client } from 'openapi-fetch';
import type { components } from '../generated/v1';
import type { Authorized } from '../session';
import type { AdminPaths } from './paths';

export type Worker = components['schemas']['WorkerDto'];

export interface Workers {
  list(signal?: AbortSignal): Promise<Worker[]>;
}

export function createWorkers(client: Client<AdminPaths>, authorized: Authorized): Workers {
  return {
    list: (signal) =>
      authorized((init) => client.GET('/api/v1/admin/workers', { ...init, signal })),
  };
}

export function workersQuery(workers: Workers) {
  return queryOptions({
    // Stryker disable next-line ArrayDeclaration,StringLiteral
    queryKey: ['admin', 'workers'],
    queryFn: ({ signal }) => workers.list(signal),
  });
}
