import { expect, it, vi } from 'vitest';
import type { Client } from 'openapi-fetch';
import type { paths } from './generated/v1';
import type { Authorized } from './session';
import { createPreferences, type UserPreferences } from './preferences';

const prefs: UserPreferences = { storyYearTransitionEnabled: true };

function setup() {
  const mockGet = vi.fn().mockResolvedValue({ data: prefs, response: new Response() });
  const mockPatch = vi.fn().mockResolvedValue({ data: prefs, response: new Response() });
  const client = { GET: mockGet, PATCH: mockPatch } as unknown as Client<paths>;
  const authorized: Authorized = async (call) => {
    const { data } = await call({ headers: { Authorization: 'Bearer test' } });
    if (data === undefined) throw new Error('no data');
    return data;
  };
  return { mockGet, mockPatch, preferences: createPreferences(client, authorized) };
}

it('calls GET /api/v1/users/me/preferences with the signal', async () => {
  const { mockGet, preferences } = setup();
  const signal = new AbortController().signal;

  await preferences.get(signal);

  expect(mockGet).toHaveBeenCalledWith('/api/v1/users/me/preferences', {
    headers: { Authorization: 'Bearer test' },
    signal,
  });
});

it('calls PATCH /api/v1/users/me/preferences with the update as body', async () => {
  const { mockPatch, preferences } = setup();
  const update = { storyYearTransitionEnabled: false };

  await preferences.patch(update);

  expect(mockPatch).toHaveBeenCalledWith('/api/v1/users/me/preferences', {
    headers: { Authorization: 'Bearer test' },
    body: update,
  });
});
