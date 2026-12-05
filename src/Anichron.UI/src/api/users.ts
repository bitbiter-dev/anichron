import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import { unlessGone, unlessMissing } from './gone';
import type { Authorized, Call } from './session';

export type AdminUser = components['schemas']['AdminUserResponse'];
export type AdminUserDetail = components['schemas']['AdminUserDetailResponse'];
export type UserChange = components['schemas']['PatchAdminUserRequest'];
export type NewUser = components['schemas']['CreateAdminUserRequest'];
export type CreatedUser = components['schemas']['AdminCreatedUserResponse'];

export interface Users {
  list(signal?: AbortSignal): Promise<AdminUser[]>;
  get(id: string, signal?: AbortSignal): Promise<AdminUserDetail | null>;
  create(user: NewUser): Promise<CreatedUser>;
  change(id: string, change: UserChange): Promise<AdminUser | null>;
  remove(id: string): Promise<true | null>;
}

export function createUsers(client: Client<paths>, authorized: Authorized): Users {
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
      unlessMissing(authorized, async (init): Promise<Call<true>> => {
        const { response, error } = await client.DELETE('/api/v1/users/{userId}', {
          ...init,
          ...path(id),
        });
        return { data: response.ok || undefined, error, response };
      }),
  };
}
