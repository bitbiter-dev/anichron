import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import type { Authorized } from './session';

export type UserPreferences = components['schemas']['UserPreferencesResponse'];
type PatchRequest = components['schemas']['PatchUserPreferencesRequest'];

export interface Preferences {
  get(signal?: AbortSignal): Promise<UserPreferences>;
  patch(update: PatchRequest): Promise<UserPreferences>;
}

export function createPreferences(client: Client<paths>, authorized: Authorized): Preferences {
  return {
    get: (signal) =>
      authorized((init) => client.GET('/api/v1/users/me/preferences', { ...init, signal })),
    patch: (update) =>
      authorized((init) => client.PATCH('/api/v1/users/me/preferences', { ...init, body: update })),
  };
}
