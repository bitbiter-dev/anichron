import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import { type Authorized, noContent, type User } from './session';

export interface Profile {
  me(): Promise<User>;
  setLanguage(language: string | null): Promise<true>;
  setOpening(enabled: boolean): Promise<true>;
  setReactions(enabled: boolean): Promise<true>;
  setYearChange(enabled: boolean): Promise<true>;
  setGlass(glass: Glass | null): Promise<true>;
}

export type Glass = components['schemas']['GlassValue'];

export function createProfile(client: Client<paths>, authorized: Authorized): Profile {
  return {
    me: () => authorized((init) => client.GET('/api/v1/users/me', init)),
    setLanguage: (language) =>
      authorized((init) =>
        noContent(client.PUT('/api/v1/users/me/language', { ...init, body: { language } })),
      ),
    setOpening: (enabled) =>
      authorized((init) =>
        noContent(client.PUT('/api/v1/users/me/opening', { ...init, body: { enabled } })),
      ),
    setReactions: (enabled) =>
      authorized((init) =>
        noContent(client.PUT('/api/v1/users/me/reactions', { ...init, body: { enabled } })),
      ),
    setYearChange: (enabled) =>
      authorized((init) =>
        noContent(client.PUT('/api/v1/users/me/year-change', { ...init, body: { enabled } })),
      ),
    setGlass: (glass) =>
      authorized((init) =>
        noContent(client.PUT('/api/v1/users/me/glass', { ...init, body: { glass } })),
      ),
  };
}
