import { useRouter } from '@tanstack/react-router';
import { useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import { languageName, languages, supported } from '../../i18n/languages';

function system() {
  // Stryker disable next-line StringLiteral
  return 'system';
}

export function useLanguageChoice() {
  const { t } = useTranslation();
  const { language } = useRouter().options.context;
  const chosen = useSyncExternalStore(language.subscribe, language.get);
  const options = [
    {
      value: system(),
      label: t('settings.languages.system', { name: languageName(language.system()) }),
    },
    ...languages().map((tag) => ({ value: tag, label: languageName(tag) })),
  ];
  const value = chosen ?? system();
  return {
    label: t('settings.language'),
    options,
    value,
    shown: new Map(options.map((option) => [option.value, option.label])).get(value),
    onChange: (value: string) => {
      language.choose(supported(value) ?? null);
    },
  };
}
