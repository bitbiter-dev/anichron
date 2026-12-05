import { http, HttpResponse } from 'msw';
import type { UserPreferences } from '../../api/preferences';

const defaultPrefs: UserPreferences = { storyYearTransitionEnabled: true };

export function preferencesSucceed(prefs: Partial<UserPreferences> = {}) {
  const stored = { ...defaultPrefs, ...prefs };
  return [
    http.get('/api/v1/users/me/preferences', () => HttpResponse.json(stored)),
    http.patch('/api/v1/users/me/preferences', async ({ request }) => {
      const patch = (await request.json()) as Partial<UserPreferences>;
      Object.assign(stored, patch);
      return HttpResponse.json(stored);
    }),
  ];
}

export function preferencesDisabled() {
  return preferencesSucceed({ storyYearTransitionEnabled: false });
}
