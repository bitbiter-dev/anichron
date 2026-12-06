import type { ParseKeys, TFunction } from 'i18next';
import type { Fields, ResultOf, Row } from './results';

type CrawlResult = ResultOf<'Crawl'>;
type Duplicates = NonNullable<CrawlResult['duplicates']>;
type Reconciliation = NonNullable<CrawlResult['reconciliation']>;
type CardName = 'checked' | 'notRead' | 'duplicates' | 'missing';
type Placement<R> = { [F in Fields<R>]-?: CardName };

export interface CrawlCard {
  title: string;
  about: string;
  info: string;
  headline: string | undefined;
  lines: Row[];
  note: string | undefined;
  warning: string | undefined;
}

function placements() {
  return {
    top: {
      found: 'checked',
      processed: 'checked',
      ingested: 'checked',
      failed: 'notRead',
      skippedUnsupported: 'notRead',
      skippedLinks: 'notRead',
      skippedFailing: 'notRead',
      duplicates: 'duplicates',
      reconciliation: 'missing',
    } satisfies Placement<CrawlResult>,
    duplicates: {
      copiesWithin: 'duplicates',
      pairsAcross: 'duplicates',
    } satisfies Placement<Duplicates>,
    reconciliation: {
      softDeleted: 'missing',
      autoRestored: 'missing',
      skippedBecause: 'missing',
    } satisfies Placement<Reconciliation>,
  };
}

function placed<R extends object>(value: R, placement: Placement<R>, card: CardName) {
  const fields = Object.entries(placement)
    .filter(([, place]) => place === card)
    .map(([field]) => [field, value[field as keyof R]]);
  return Object.fromEntries(fields) as Partial<R>;
}

function key(card: CardName, part: string) {
  return `workItems.results.Crawl.cards.${card}.${part}` as ParseKeys;
}

function lines(t: TFunction, card: CardName, counts: object): Row[] {
  return Object.entries(counts as Record<string, number>).map(([field, value]) => ({
    label: t(key(card, field)),
    value: t('workItems.number', { value }),
  }));
}

function card(t: TFunction, name: CardName, parts: Partial<CrawlCard>): CrawlCard {
  const title = t(key(name, 'title'));
  return {
    title,
    about: t('workItems.results.Crawl.cards.about', { title }),
    info: t(key(name, 'info')),
    headline: undefined,
    lines: [],
    note: undefined,
    warning: undefined,
    ...parts,
  };
}

function absent(t: TFunction, partial: boolean) {
  return t(
    partial
      ? 'workItems.results.Crawl.cards.notCounted'
      : 'workItems.results.Crawl.cards.couldNotCount',
  );
}

function checked(t: TFunction, result: CrawlResult) {
  const { found, processed, ...counts } = placed(result, placements().top, 'checked');
  return card(t, 'checked', {
    headline: t(key('checked', 'headline'), { processed, found }),
    lines: lines(t, 'checked', counts),
  });
}

function notRead(t: TFunction, result: CrawlResult) {
  return card(t, 'notRead', {
    lines: lines(t, 'notRead', placed(result, placements().top, 'notRead')),
  });
}

function duplicates(t: TFunction, result: CrawlResult, partial: boolean) {
  const { duplicates: value } = placed(result, placements().top, 'duplicates');
  if (!value) return card(t, 'duplicates', { note: absent(t, partial) });
  return card(t, 'duplicates', {
    lines: lines(t, 'duplicates', placed(value, placements().duplicates, 'duplicates')),
  });
}

function missing(t: TFunction, result: CrawlResult, partial: boolean) {
  const { reconciliation: value } = placed(result, placements().top, 'missing');
  if (!value) return card(t, 'missing', { note: absent(t, partial) });
  const { skippedBecause, ...counts } = placed(value, placements().reconciliation, 'missing');
  return card(t, 'missing', {
    lines: lines(t, 'missing', counts),
    warning: skippedBecause
      ? t(key('missing', 'skipped'), {
          reason: t(`workItems.results.enums.MissingFileSkip.${skippedBecause}`),
          interpolation: { escapeValue: false },
        })
      : undefined,
  });
}

export function crawlCards(t: TFunction, result: CrawlResult, partial: boolean) {
  return [
    checked(t, result),
    notRead(t, result),
    duplicates(t, result, partial),
    missing(t, result, partial),
  ];
}
