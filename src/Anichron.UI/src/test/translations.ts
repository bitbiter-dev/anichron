import de from '../i18n/locales/de.json';
import type { Loaders } from '../i18n/languages';

export function bundledTranslations(): Loaders {
  return { de: () => Promise.resolve(de) };
}
