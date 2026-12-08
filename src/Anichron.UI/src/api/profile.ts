import type { Client } from 'openapi-fetch';
import type { paths } from './generated/v1';
import { type Authorized, noContent, type User } from './session';

export interface Profile {
  me(): Promise<User>;
  setLanguage(language: string | null): Promise<true>;
  setYearTransition(enabled: boolean): Promise<true>;
}

export function createProfile(client: Client<paths>, authorized: Authorized): Profile {
  return {
    me: () => authorized((init) => client.GET('/api/v1/users/me', init)),
    setLanguage: (language) =>
      authorized((init) =>
        noContent(client.PUT('/api/v1/users/me/language', { ...init, body: { language } })),
      ),
    setYearTransition: (enabled) =>
      authorized((init) =>
        noContent(client.PUT('/api/v1/users/me/year-transition', { ...init, body: { enabled } })),
      ),
  };
}
