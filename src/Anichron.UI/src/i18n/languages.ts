import type en from './locales/en.json';

export function languages() {
  return ['en', 'de', 'de-CH'] as const;
}
export type Language = ReturnType<typeof languages>[number];

export function supported(tag: string | null | undefined) {
  return languages().find((language) => language === tag);
}

function fromBrowser(tag: string): Language | undefined {
  const { language, region } = new Intl.Locale(tag);
  if (language === 'de') return region === 'CH' || region === 'LI' ? 'de-CH' : 'de';
  return supported(language);
}

export function resolveLanguage(stored: string | null, browser: readonly string[]): Language {
  return supported(stored) ?? browser.map(fromBrowser).find(Boolean) ?? 'en';
}

export function languageName(tag: Language) {
  const names = new Intl.DisplayNames([tag], { type: 'language', languageDisplay: 'standard' });
  return names.of(tag) ?? tag;
}

export type LoadGerman = () => Promise<typeof en>;

export async function loadGerman(): Promise<typeof en> {
  const { default: de } = (await import('./locales/de.json')) as { default: typeof en };
  return de;
}

export async function translation(
  language: string,
  german: LoadGerman,
): Promise<Partial<typeof en>> {
  if (language !== 'de' && language !== 'de-CH') return {};
  const de = await german();
  return language === 'de'
    ? de
    : (JSON.parse(JSON.stringify(de).replaceAll('ß', 'ss')) as typeof en);
}
