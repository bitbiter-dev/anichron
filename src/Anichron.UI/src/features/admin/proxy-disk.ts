import type { TFunction } from 'i18next';
import type { Worker } from '../../api/workers';

const bytesPerGigabyte = 1_000_000_000;

export function proxyDiskWarning(t: TFunction, workers: readonly Worker[] | undefined) {
  const short = (workers ?? []).flatMap((worker) => worker.shortOfSpaceFreeBytes ?? []);
  if (short.length === 0) return undefined;
  return t('workItems.workers.shortOfSpace', { free: Math.min(...short) / bytesPerGigabyte });
}
