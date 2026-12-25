import type { TFunction } from 'i18next';
import type { WorkItem } from '../../../api/admin/work-items';
import { mainCounts, type ResultOf, type Walked, type WorkResult } from './results';

type Summarise<R> = (t: TFunction, result: R) => string[];

function ifAny(count: number, text: string) {
  return count > 0 ? [text] : [];
}

function failures(t: TFunction, failed: number) {
  return ifAny(failed, t('workItems.summaries.failed', { count: failed }));
}

function waiting(t: TFunction, count: number) {
  return ifAny(count, t('workItems.summaries.waitingForSpace', { count }));
}

function crawl(t: TFunction, { found, processed, failed, waitingForSpace }: ResultOf<'Crawl'>) {
  return [
    t('workItems.summaries.Crawl.checked', { processed, found }),
    ...failures(t, failed),
    ...waiting(t, waitingForSpace),
  ];
}

function besides() {
  return {
    BurstDetection: (t, { created }) =>
      ifAny(created, t('workItems.summaries.BurstDetection.created', { count: created })),
    CompactPreview: (t, { remaining, failed, waitingForSpace }) => [
      ...ifAny(remaining, t('workItems.summaries.CompactPreview.remaining', { count: remaining })),
      ...failures(t, failed),
      ...waiting(t, waitingForSpace),
    ],
    AssetPurge: () => [],
    TokenCleanup: () => [],
    WorkItemRetention: (t, { workersForgotten }) =>
      ifAny(
        workersForgotten,
        t('workItems.summaries.WorkItemRetention.workersForgotten', { count: workersForgotten }),
      ),
    ProxySweep: (t, { temporaryFiles }) =>
      ifAny(
        temporaryFiles,
        t('workItems.summaries.ProxySweep.temporaryFiles', { count: temporaryFiles }),
      ),
    ProxyDeletion: (t, { failed }) => failures(t, failed),
  } satisfies { [K in Walked]: Summarise<ResultOf<K>> };
}

type Lead = {
  [K in Walked]: `workItems.summaries.${K}.${ReturnType<typeof mainCounts>[K]}`;
}[Walked];

function walked(t: TFunction, result: ResultOf<Walked>) {
  const main = mainCounts()[result.kind];
  const count = (result as unknown as Record<string, number>)[main];
  const rest = besides()[result.kind] as Summarise<ResultOf<Walked>>;
  return [t(`workItems.summaries.${result.kind}.${main}` as Lead, { count }), ...rest(t, result)];
}

function summarise(t: TFunction, result: WorkResult) {
  const parts = result.kind === 'Crawl' ? crawl(t, result) : walked(t, result);
  return parts.join(' · ');
}

export function summaryOf(t: TFunction, { status, result }: WorkItem, open: boolean) {
  if (open || status === 'Running' || result === null) return undefined;
  return summarise(t, result);
}
