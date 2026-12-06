import { useRouter } from '@tanstack/react-router';
import { useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import { languageName, languages, supported } from '../../i18n/languages';

function system() {
  // Stryker disable next-line StringLiteral
  return 'system';
}

export function useLanguageSelect() {
  const { t } = useTranslation();
  const { language, toasts } = useRouter().options.context;
  const chosen = useSyncExternalStore(language.subscribe, language.get);
  return {
    label: t('settings.language'),
    items: [
      {
        id: system(),
        text: t('settings.languages.system', { name: languageName(language.system()) }),
      },
      ...languages().map((tag) => ({ id: tag, text: languageName(tag) })),
    ],
    value: chosen ?? system(),
    onChange: (id: string) => {
      language.choose(supported(id) ?? null).catch(() => {
        toasts.show({ message: 'settings.languageNotSaved' });
      });
    },
  };
}
