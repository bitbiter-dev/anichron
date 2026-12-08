import type { i18n } from 'i18next';
import type { ApiClient } from '../api/client';
import type { LanguageChoice } from '../shared/language';
import type { Settings } from '../shared/settings';
import type { ThemeChoice } from '../shared/theme';

export interface AppContext {
  api: ApiClient;
  theme: ThemeChoice;
  language: LanguageChoice;
  settings: Settings;
  i18n: i18n;
}

export function startApp({ api, theme, language, settings, i18n }: AppContext) {
  const followLanguage = (language: string) => {
    document.documentElement.lang = language;
  };
  followLanguage(i18n.language);
  i18n.on('languageChanged', followLanguage);
  const stops = [
    api.session.watch(),
    theme.watch(),
    language.watch(),
    settings.watch(),
    () => {
      i18n.off('languageChanged', followLanguage);
    },
  ];
  return () => {
    for (const stop of stops) stop();
  };
}
