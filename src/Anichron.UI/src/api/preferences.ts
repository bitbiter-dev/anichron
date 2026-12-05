import type { Authorized } from './session';

export interface UserPreferences {
  storyYearTransitionEnabled: boolean;
}

export interface Preferences {
  get(signal?: AbortSignal): Promise<UserPreferences>;
  patch(update: Partial<UserPreferences>): Promise<UserPreferences>;
}

export function createPreferences(authorized: Authorized): Preferences {
  async function request(init: { headers: { Authorization: string } }, input: RequestInit) {
    const response = await fetch('/api/v1/users/me/preferences', {
      headers: init.headers,
      ...input,
    });
    const body: unknown = response.ok ? await response.json() : undefined;
    const errorBody: unknown = response.ok
      ? undefined
      : await response.json().catch(() => undefined);
    const data = response.ok ? (body as UserPreferences) : undefined;
    return { data, error: errorBody, response };
  }
  return {
    get: (signal) => authorized((init) => request(init, { signal })),
    patch: (update) =>
      authorized((init) =>
        request(init, {
          method: 'PATCH',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(update),
        }),
      ),
  };
}
