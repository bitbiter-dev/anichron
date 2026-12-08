import type en from './locales/en.json';

export function languages() {
  return ['en', 'de', 'de-CH'] as const;
}
export type Language = ReturnType<typeof languages>[number];

export function supported(tag: string | null | undefined) {
  return languages().find((language) => language === tag);
}

function browserAliases(): Partial<Record<string, Language>> {
  return { 'de-LI': 'de-CH' };
}

function fromBrowser(tag: string): Language | undefined {
  const { language, region } = new Intl.Locale(tag);
  const regional = [language, region].join('-');
  return supported(regional) ?? browserAliases()[regional] ?? supported(language);
}

export function resolveLanguage(stored: string | null, browser: readonly string[]): Language {
  return supported(stored) ?? browser.map(fromBrowser).find(Boolean) ?? 'en';
}

export function languageName(tag: Language) {
  const names = new Intl.DisplayNames([tag], { type: 'language', languageDisplay: 'standard' });
  return names.of(tag) ?? tag;
}

export type Translations = typeof en;
export type Loaders = Readonly<Record<'de', () => Promise<Translations>>>;

export function loaders(): Loaders {
  return {
    de: async () => {
      const { default: de } = (await import('./locales/de.json')) as { default: Translations };
      return de;
    },
  };
}

function swissSpelling(german: Translations) {
  return JSON.parse(JSON.stringify(german).replaceAll('ß', 'ss')) as Translations;
}

function sources() {
  return {
    en: undefined,
    de: { load: 'de', transform: (de: Translations) => de },
    'de-CH': { load: 'de', transform: swissSpelling },
  } as const satisfies Record<
    Language,
    { load: keyof Loaders; transform: (t: Translations) => Translations } | undefined
  >;
}

export async function translation(language: string, load: Loaders): Promise<Partial<Translations>> {
  const tag = supported(language);
  const source = tag && sources()[tag];
  return source ? source.transform(await load[source.load]()) : {};
}
