import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import type { Authorized } from './session';

export type AdminUser = components['schemas']['AdminUserResponse'];

export interface Users {
  list(signal?: AbortSignal): Promise<AdminUser[]>;
}

export function createUsers(client: Client<paths>, authorized: Authorized): Users {
  return {
    list: (signal) => authorized((init) => client.GET('/api/v1/users', { ...init, signal })),
  };
}
