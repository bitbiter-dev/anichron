import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import { unlessGone } from './gone';
import type { Authorized } from './session';

export type AdminUser = components['schemas']['AdminUserResponse'];
export type AdminUserDetail = components['schemas']['AdminUserDetailResponse'];

export interface Users {
  list(signal?: AbortSignal): Promise<AdminUser[]>;
  get(id: string, signal?: AbortSignal): Promise<AdminUserDetail | null>;
}

export function createUsers(client: Client<paths>, authorized: Authorized): Users {
  return {
    list: (signal) => authorized((init) => client.GET('/api/v1/users', { ...init, signal })),
    get: (id, signal) =>
      unlessGone(authorized, (init) =>
        client.GET('/api/v1/users/{userId}', {
          ...init,
          signal,
          params: { path: { userId: id } },
        }),
      ),
  };
}
