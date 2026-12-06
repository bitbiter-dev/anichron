import i18next, { type i18n } from 'i18next';
import { initReactI18next } from 'react-i18next';
import { translations, type Language } from './languages';

export function createI18n(dateLocale: string, language: Language): i18n {
  const instance = i18next.createInstance();
  void instance.use(initReactI18next).init({
    lng: language,
    fallbackLng: 'en',
    resources: Object.fromEntries(
      Object.entries(translations()).map(([tag, translation]) => [tag, { translation }]),
    ),
  });
  const formatter = instance.services.formatter as NonNullable<typeof instance.services.formatter>;
  formatter.addCached('datetime', (_lng, options: Intl.DateTimeFormatOptions) => {
    const format = new Intl.DateTimeFormat(dateLocale, {
      ...options,
      calendar: 'gregory',
      numberingSystem: 'latn',
    });
    return (value: Date) => format.format(value);
  });
  return instance;
}
