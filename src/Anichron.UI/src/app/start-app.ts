import type { i18n } from 'i18next';
import type { ApiClient } from '../api/client';
import type { GlassChoice } from '../shared/glass';
import type { LanguageChoice } from '../shared/language';
import type { Settings } from '../shared/settings';
import type { ThemeChoice } from '../shared/theme';
import { showRingsAfterKeys } from './focus-rings';
import { stopTouchMenus } from './long-press';
import { countStandInClicksAsTouch } from './touch-focus';

export interface AppContext {
  api: ApiClient;
  theme: ThemeChoice;
  language: LanguageChoice;
  glass: GlassChoice;
  settings: Settings;
  i18n: i18n;
}

export function startApp({ api, theme, language, glass, settings, i18n }: AppContext) {
  const followLanguage = (language: string) => {
    document.documentElement.lang = language;
  };
  followLanguage(i18n.language);
  i18n.on('languageChanged', followLanguage);
  const stops = [
    api.session.watch(),
    api.media.unwatchLeaving,
    theme.watch(),
    language.watch(),
    glass.watch(),
    settings.watch(),
    stopTouchMenus(),
    countStandInClicksAsTouch(),
    showRingsAfterKeys(),
    () => {
      i18n.off('languageChanged', followLanguage);
    },
  ];
  return () => {
    for (const stop of stops) stop();
  };
}
