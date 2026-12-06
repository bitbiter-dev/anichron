import type { i18n } from 'i18next';
import type { Profile } from '../api/profile';
import type { Session } from '../api/session';
import type { Tabs } from '../api/tabs';
import { languages, resolveLanguage, type Language } from '../i18n/languages';
import { createChanges } from './listen';

export type LanguageChoice = ReturnType<typeof createLanguageChoice>;

export interface LanguageSources {
  i18n: i18n;
  tabs: Tabs;
  browser: readonly string[];
}

interface Account {
  session: Session;
  profile: Profile;
}

export function createLanguageChoice({ session, profile }: Account, sources: LanguageSources) {
  const { i18n, tabs, browser } = sources;
  let stored: Language | null = null;
  const changes = createChanges();
  const apply = (language: string | null | undefined) => {
    stored = languages().find((tag) => tag === language) ?? null;
    void i18n.changeLanguage(resolveLanguage(stored, browser));
    changes.notify();
  };
  return {
    get: () => stored,
    system: () => resolveLanguage(null, browser),
    choose: async (language: Language | null) => {
      await profile.setLanguage(language);
      apply(language);
      tabs.announce('language-changed');
    },
    subscribe: changes.subscribe,
    watch: () => {
      const follow = () => {
        apply(session.user()?.language);
      };
      follow();
      const stopFollowing = session.onChange(follow);
      const stopListening = tabs.listen((message) => {
        if (message === 'language-changed')
          profile.me().then(
            (user) => {
              apply(user.language);
            },
            () => undefined,
          );
      });
      return () => {
        stopFollowing();
        stopListening();
      };
    },
  };
}
