import type { i18n } from 'i18next';
import type { ApiClient } from '../api/client';
import type { ThemeChoice } from '../shared/theme';

export interface AppContext {
  api: ApiClient;
  theme: ThemeChoice;
  i18n: i18n;
}

export function startApp({ api, theme, i18n }: AppContext) {
  const followLanguage = (language: string) => {
    document.documentElement.lang = language;
  };
  followLanguage(i18n.language);
  i18n.on('languageChanged', followLanguage);
  const stops = [
    api.session.watch(),
    theme.watch(),
    () => {
      i18n.off('languageChanged', followLanguage);
    },
  ];
  return () => {
    for (const stop of stops) stop();
  };
}
