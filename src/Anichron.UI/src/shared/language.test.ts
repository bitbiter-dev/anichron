import { createInstance } from 'i18next';
import { expect, it, vi } from 'vitest';
import type { Profile } from '../api/profile';
import type { Session } from '../api/session';
import { sharedTabs } from '../test/tabs';
import { createLanguageChoice } from './language';

it('tells its subscribers of a language chosen', async () => {
  const profile: Profile = {
    me: () => Promise.reject(new Error('not read')),
    setLanguage: () => Promise.resolve(true),
  };
  const i18n = createInstance();
  await i18n.init({ lng: 'en', resources: {} });
  const choice = createLanguageChoice(
    { session: {} as Session, profile },
    { i18n, tabs: sharedTabs().tab(), browser: [] },
  );
  const listener = vi.fn();
  choice.subscribe(listener);

  await choice.choose('de');

  expect(listener).toHaveBeenCalledTimes(1);
  expect(choice.get()).toBe('de');
});
