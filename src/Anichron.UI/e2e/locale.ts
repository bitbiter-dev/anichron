import i18next, { type ParseKeys } from 'i18next';
import en from '../src/i18n/locales/en.json' with { type: 'json' };

const i18n = i18next.createInstance();
void i18n.init({ lng: 'en', resources: { en: { translation: en } }, initAsync: false });

export const text = i18n.getFixedT('en');

const escaped = (literal: string) => literal.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

export const seenDay = (day: string) => text('onThisDay.seenDay', { day });

const eitherState = (day: string) =>
  `(${[seenDay(day), text('onThisDay.unseenDay', { day })].map(escaped).join('|')})`;

export const anyDay = (day: string) => new RegExp(`^${eitherState(day)}$`);

export function anyCount(key: Extract<ParseKeys, `${string}.showAll`>) {
  const many = 987_654_321;
  const counted = escaped(text(key, { count: many })).replace(
    escaped(many.toLocaleString('en')),
    '[\\d,]+',
  );
  return new RegExp(`^${counted}$`);
}

export const anyFlashback = () =>
  new RegExp(`^${escaped(text('story.title', { date: '\0' })).replace('\0', '.+')}$`);

export function anyTodayCard(day: string) {
  const detail = escaped(text('onThisDay.cardDetail', { day: '\0' }));
  return new RegExp(
    `^${escaped(text('onThisDay.title'))}\\s?${detail.replace('\0', eitherState(day))}$`,
  );
}
