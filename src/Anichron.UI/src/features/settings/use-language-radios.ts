import { useRouter } from '@tanstack/react-router';
import { useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import { languageName, languages, supported } from '../../i18n/languages';
import { actionFailure } from '../../shared/messages';

function system() {
  // Stryker disable next-line StringLiteral
  return 'system';
}

export function useLanguageRadios() {
  const { t } = useTranslation();
  const { language, toasts } = useRouter().options.context;
  const chosen = useSyncExternalStore(language.subscribe, language.get);
  return {
    label: t('settings.language'),
    options: [
      {
        value: system(),
        label: t('settings.languages.system', { name: languageName(language.system()) }),
      },
      ...languages().map((tag) => ({ value: tag, label: languageName(tag) })),
    ],
    value: chosen ?? system(),
    onChange: (value: string) => {
      language.choose(supported(value) ?? null).catch((error: unknown) => {
        toasts.show({ message: actionFailure(error, new Map(), 'settings.languageNotSaved') });
      });
    },
  };
}
