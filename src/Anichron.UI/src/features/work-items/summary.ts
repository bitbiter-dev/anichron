import type { TFunction } from 'i18next';
import type { WorkItem } from '../../api/work-items';
import type { Kind, ResultOf, WorkResult } from './results';

type Summarise<R> = (t: TFunction, result: R) => string[];

function some(count: number, text: string) {
  return count > 0 ? [text] : [];
}

function summaries() {
  return {
    Crawl: (t, { found, processed, failed }) => [
      t('workItems.summaries.Crawl.checked', { processed, found }),
      ...some(failed, t('workItems.summaries.failed', { count: failed })),
    ],
    BurstDetection: (t, { checked, created }) => [
      t('workItems.summaries.BurstDetection.checked', { count: checked }),
      ...some(created, t('workItems.summaries.BurstDetection.created', { count: created })),
    ],
    CompactPreview: (t, { converted, remaining, failed }) => [
      t('workItems.summaries.CompactPreview.converted', { count: converted }),
      ...some(remaining, t('workItems.summaries.CompactPreview.remaining', { count: remaining })),
      ...some(failed, t('workItems.summaries.failed', { count: failed })),
    ],
    AssetPurge: (t, { purged }) => [t('workItems.summaries.AssetPurge.purged', { count: purged })],
    TokenCleanup: (t, { deleted }) => [
      t('workItems.summaries.TokenCleanup.deleted', { count: deleted }),
    ],
    WorkItemRetention: (t, { deleted, workersForgotten }) => [
      t('workItems.summaries.WorkItemRetention.deleted', { count: deleted }),
      ...some(
        workersForgotten,
        t('workItems.summaries.WorkItemRetention.workersForgotten', { count: workersForgotten }),
      ),
    ],
    ProxySweep: (t, { orphans, temporaryFiles }) => [
      t('workItems.summaries.ProxySweep.orphans', { count: orphans }),
      ...some(
        temporaryFiles,
        t('workItems.summaries.ProxySweep.temporaryFiles', { count: temporaryFiles }),
      ),
    ],
    ProxyDeletion: (t, { deleted, failed }) => [
      t('workItems.summaries.ProxyDeletion.deleted', { count: deleted }),
      ...some(failed, t('workItems.summaries.failed', { count: failed })),
    ],
  } satisfies { [K in Kind]: Summarise<ResultOf<K>> };
}

function summarise(t: TFunction, result: WorkResult) {
  const summarise = summaries()[result.kind] as Summarise<WorkResult>;
  return summarise(t, result).join(' · ');
}

export function summaryOf(t: TFunction, { status, result }: WorkItem, open: boolean) {
  if (open || status === 'Running' || result === null) return undefined;
  return summarise(t, result);
}
