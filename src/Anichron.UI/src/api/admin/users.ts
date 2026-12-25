import { queryOptions } from '@tanstack/react-query';
import type { Client } from 'openapi-fetch';
import type { components } from '../generated/v1';
import { unlessGone, unlessMissing } from '../gone';
import { type Authorized, noContent } from '../session';
import type { AdminPaths } from './paths';

export type AdminUser = components['schemas']['AdminUserResponse'];
export type AdminUserDetail = components['schemas']['AdminUserDetailResponse'];
export type UserChange = components['schemas']['PatchAdminUserRequest'];
export type NewUser = components['schemas']['CreateAdminUserRequest'];
export type CreatedUser = components['schemas']['AdminCreatedUserResponse'];
export type PasswordReset = components['schemas']['AdminPasswordResetResponse'];

export interface Users {
  list(signal?: AbortSignal): Promise<AdminUser[]>;
  get(id: string, signal?: AbortSignal): Promise<AdminUserDetail | null>;
  create(user: NewUser): Promise<CreatedUser>;
  change(id: string, change: UserChange): Promise<AdminUser | null>;
  remove(id: string): Promise<true | null>;
  reset(id: string): Promise<PasswordReset | null>;
}

export function createUsers(client: Client<AdminPaths>, authorized: Authorized): Users {
  const path = (id: string) => ({ params: { path: { userId: id } } });
  return {
    list: (signal) => authorized((init) => client.GET('/api/v1/users', { ...init, signal })),
    get: (id, signal) =>
      unlessGone(authorized, (init) =>
        client.GET('/api/v1/users/{userId}', { ...init, signal, ...path(id) }),
      ),
    create: (user) => authorized((init) => client.POST('/api/v1/users', { ...init, body: user })),
    change: (id, change) =>
      unlessMissing(authorized, (init) =>
        client.PATCH('/api/v1/users/{userId}', { ...init, ...path(id), body: change }),
      ),
    remove: (id) =>
      unlessMissing(authorized, (init) =>
        noContent(client.DELETE('/api/v1/users/{userId}', { ...init, ...path(id) })),
      ),
    reset: (id) =>
      unlessMissing(authorized, (init) =>
        client.POST('/api/v1/users/{userId}/password-reset', { ...init, ...path(id) }),
      ),
  };
}

export function usersKey() {
  return ['users'] as const;
}

export function usersQuery(users: Users) {
  return queryOptions({
    queryKey: usersKey(),
    queryFn: ({ signal }) => users.list(signal),
  });
}
