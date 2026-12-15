import { queryOptions } from '@tanstack/react-query';
import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import type { Authorized } from './session';

export type Worker = components['schemas']['WorkerDto'];

export interface Workers {
  list(signal?: AbortSignal): Promise<Worker[]>;
}

export function createWorkers(client: Client<paths>, authorized: Authorized): Workers {
  return {
    list: (signal) =>
      authorized((init) => client.GET('/api/v1/admin/workers', { ...init, signal })),
  };
}

// Stryker disable next-line BlockStatement
function workersKey() {
  // Stryker disable next-line ArrayDeclaration,StringLiteral
  return ['admin', 'workers'] as const;
}

export function workersQuery(workers: Workers) {
  return queryOptions({
    queryKey: workersKey(),
    queryFn: ({ signal }) => workers.list(signal),
  });
}
