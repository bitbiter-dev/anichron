import { readFileSync } from 'node:fs';

interface Catalog {
  [key: string]: string | Catalog;
}

const catalog = JSON.parse(
  readFileSync(new URL('../src/i18n/locales/en.json', import.meta.url), 'utf8'),
) as Catalog;

export function text(key: `${string}.${string}`, values: Record<string, string | number> = {}) {
  const template = key
    .split('.')
    .reduce<string | Catalog | undefined>(
      (found, name) => (typeof found === 'object' ? found[name] : undefined),
      catalog,
    );
  if (typeof template !== 'string') throw new Error(`en.json has no ${key}`);
  return template.replace(/\{\{(\w+)\}\}/g, (_, value: string) => String(values[value]));
}

const escaped = (literal: string) => literal.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

export const seenDay = (day: string) => text('onThisDay.seenDay', { day });

const eitherState = (day: string) =>
  `(${[seenDay(day), text('onThisDay.unseenDay', { day })].map(escaped).join('|')})`;

export const anyDay = (day: string) => new RegExp(`^${eitherState(day)}$`);

export function anyTodayCard(day: string) {
  const detail = escaped(text('onThisDay.cardDetail', { day: '\0' }));
  return new RegExp(
    `^${escaped(text('onThisDay.title'))}\\s?${detail.replace('\0', eitherState(day))}$`,
  );
}
