import i18next, { type ParseKeys } from 'i18next';
import { takenFormat } from '../src/features/hidden/hidden';
import de from '../src/i18n/locales/de.json' with { type: 'json' };
import en from '../src/i18n/locales/en.json' with { type: 'json' };

const i18n = i18next.createInstance();
void i18n.init({
  lng: 'en',
  resources: { en: { translation: en }, de: { translation: de } },
  initAsync: false,
});

export const text = i18n.getFixedT('en');
export const germanText = i18n.getFixedT('de');

const escaped = (literal: string) => literal.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

export const blank = '\0';

export const anyText = (key: ParseKeys, options: Record<string, unknown>) =>
  new RegExp(`^${escaped(text(key, options)).replaceAll(blank, '.+')}$`);

export const anyCount = (key: ParseKeys, options: Record<string, unknown> = {}) =>
  new RegExp(escaped(text(key, { ...options, count: 99 })).replace('99', '\\d+'));

export const startingWith = (literal: string) => new RegExp(`^${escaped(literal)}`);

export const memoryName = (
  kind: 'photo' | 'video' | 'livePhoto' | 'burst',
  year: number,
  place: number,
  count: number,
) => text('story.memory', { kind: text(`story.${kind}`), year, place, count });

export const hiddenName = (kind: 'photo' | 'video' | 'livePhoto' | 'burst', taken: string) =>
  text('hidden.memory', {
    kind: text(`story.${kind}`),
    taken: new Date(`${taken}T00:00:00Z`),
    formatParams: takenFormat(),
  });

export const seenDay = (day: string) => text('onThisDay.seenDay', { day });

const eitherState = (day: string) =>
  `(${[seenDay(day), text('onThisDay.unseenDay', { day })].map(escaped).join('|')})`;

export const anyDay = (day: string) => new RegExp(`^${eitherState(day)}$`);

export const anyFlashback = () => anyText('story.title', { date: blank });

export function anyTodayCard(day: string) {
  const name = escaped(text('onThisDay.cardName', { day: blank }));
  return new RegExp(`^${name.replace(blank, eitherState(day))}$`);
}
