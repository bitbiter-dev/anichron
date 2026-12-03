import i18next, { type i18n } from 'i18next';
import { initReactI18next } from 'react-i18next';
import en from './locales/en.json';

export function createI18n(dateLocale: string): i18n {
  const instance = i18next.createInstance();
  void instance.use(initReactI18next).init({
    lng: 'en',
    resources: { en: { translation: en } },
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
