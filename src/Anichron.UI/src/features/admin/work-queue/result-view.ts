import type { TFunction } from 'i18next';
import type { WorkItem } from '../../../api/admin/work-items';
import { type CrawlCard, crawlCards } from './crawl';
import { type Info, infoOf, type Row, rowsOf } from './results';

export interface CardsView {
  heading: string;
  cards: CrawlCard[];
}

export interface RowsView {
  heading: string;
  rows: Row[];
  info: Info | undefined;
}

export function resultViewOf(
  t: TFunction,
  { result, resultIsPartial }: WorkItem,
): CardsView | RowsView | null {
  if (result === null) return null;
  const heading = t(resultIsPartial ? 'workItems.partialResult' : 'workItems.result');
  return result.kind === 'Crawl'
    ? { heading, cards: crawlCards(t, result, resultIsPartial) }
    : { heading, rows: rowsOf(t, result), info: infoOf(t, result) };
}
