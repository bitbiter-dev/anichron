import type en from '../i18n/locales/en.json';
import de from '../i18n/locales/de.json';

export function bundledGerman(): Promise<typeof en> {
  return Promise.resolve(de);
}
