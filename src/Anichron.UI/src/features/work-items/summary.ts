import type { TFunction } from 'i18next';
import type { WorkItem } from '../../api/work-items';
import type { Kind, ResultOf, WorkResult } from './results';

type Summarise<R> = (t: TFunction, result: R) => string[];

function ifAny(count: number, text: string) {
  return count > 0 ? [text] : [];
}

function summaries() {
  return {
    Crawl: (t, { found, processed, failed }) => [
      t('workItems.summaries.Crawl.checked', { processed, found }),
      ...ifAny(failed, t('workItems.summaries.failed', { count: failed })),
    ],
    BurstDetection: (t, { checked, created }) => [
      t('workItems.summaries.BurstDetection.checked', { count: checked }),
      ...ifAny(created, t('workItems.summaries.BurstDetection.created', { count: created })),
    ],
    CompactPreview: (t, { converted, remaining, failed }) => [
      t('workItems.summaries.CompactPreview.converted', { count: converted }),
      ...ifAny(remaining, t('workItems.summaries.CompactPreview.remaining', { count: remaining })),
      ...ifAny(failed, t('workItems.summaries.failed', { count: failed })),
    ],
    AssetPurge: (t, { purged }) => [t('workItems.summaries.AssetPurge.purged', { count: purged })],
    TokenCleanup: (t, { deleted }) => [
      t('workItems.summaries.TokenCleanup.deleted', { count: deleted }),
    ],
    WorkItemRetention: (t, { deleted, workersForgotten }) => [
      t('workItems.summaries.WorkItemRetention.deleted', { count: deleted }),
      ...ifAny(
        workersForgotten,
        t('workItems.summaries.WorkItemRetention.workersForgotten', { count: workersForgotten }),
      ),
    ],
    ProxySweep: (t, { orphans, temporaryFiles }) => [
      t('workItems.summaries.ProxySweep.orphans', { count: orphans }),
      ...ifAny(
        temporaryFiles,
        t('workItems.summaries.ProxySweep.temporaryFiles', { count: temporaryFiles }),
      ),
    ],
    ProxyDeletion: (t, { deleted, failed }) => [
      t('workItems.summaries.ProxyDeletion.deleted', { count: deleted }),
      ...ifAny(failed, t('workItems.summaries.failed', { count: failed })),
    ],
  } satisfies { [K in Kind]: Summarise<ResultOf<K>> };
}

function summarise(t: TFunction, result: WorkResult) {
  const parts = summaries()[result.kind] as Summarise<WorkResult>;
  return parts(t, result).join(' · ');
}

export function summaryOf(t: TFunction, { status, result }: WorkItem, open: boolean) {
  if (open || status === 'Running' || result === null) return undefined;
  return summarise(t, result);
}
