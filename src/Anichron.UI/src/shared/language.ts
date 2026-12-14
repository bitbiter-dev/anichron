import type { i18n } from 'i18next';
import type { Session } from '../api/session';
import { resolveLanguage, supported, type Language } from '../i18n/languages';
import type { Settings } from './settings';

export type LanguageChoice = ReturnType<typeof createLanguageChoice>;

export interface LanguageSources {
  i18n: i18n;
  browser: readonly string[];
}

export function createLanguageChoice(
  { session }: { session: Session },
  settings: Settings,
  { i18n, browser }: LanguageSources,
) {
  const get = () => supported(session.user()?.language) ?? null;
  return {
    get,
    system: () => resolveLanguage(null, browser),
    choose: (language: Language | null) => {
      void settings.choose('language', language, 'settings.languageNotSaved');
    },
    subscribe: session.onChange,
    watch: () =>
      session.onChange(() => {
        void i18n.changeLanguage(resolveLanguage(get(), browser));
      }),
  };
}
