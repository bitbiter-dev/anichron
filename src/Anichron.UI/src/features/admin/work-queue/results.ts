import type { TFunction } from 'i18next';
import type { WorkItem } from '../../../api/admin/work-items';
import { workItemTimeFormat } from './view';

export type WorkResult = NonNullable<WorkItem['result']>;
export type Kind = WorkResult['kind'];
export type ResultOf<K extends Kind> = Extract<WorkResult, { kind: K }>;
export type Walked = Exclude<Kind, 'Crawl'>;
export type Fields<R> = Exclude<keyof R, 'kind'> & string;
type ResultKey = { [K in Walked]: `workItems.results.${K}.${Fields<ResultOf<K>>}` }[Walked];

export interface Row {
  label: string;
  value: string;
}

type Present<T> = (t: TFunction, key: string, value: T) => Row[];
type Presenter<R> = { [F in Fields<R>]-?: Present<R[F]> };
type Untyped = Record<string, Present<never>>;

function nothing(): Row[] {
  return [];
}

function row(t: TFunction, key: string, value: string): Row[] {
  return [{ label: t(key as ResultKey), value }];
}

function count(t: TFunction, key: string, value: number) {
  return row(t, key, t('workItems.number', { value }));
}

function bytes(t: TFunction, key: string, value: number) {
  return row(t, key, t('workItems.bytes', { value }));
}

function instant(t: TFunction, key: string, value: string) {
  return row(
    t,
    key,
    t('workItems.at', {
      at: new Date(value),
      formatParams: { at: workItemTimeFormat() },
    }),
  );
}

function walk(t: TFunction, kind: Walked, value: object) {
  const fields = value as Record<string, unknown>;
  const main = mainCounts()[kind] as string;
  return Object.entries(presenters()[kind] as Untyped)
    .filter(([field]) => fields[field] !== 0 || field === main)
    .flatMap(([field, present]) =>
      present(t, `workItems.results.${kind}.${field}`, fields[field] as never),
    );
}

function presenters() {
  return {
    TokenCleanup: { deleted: count },
    WorkItemRetention: { deleted: count, finishedBefore: instant, workersForgotten: count },
    BurstDetection: {
      checked: count,
      created: count,
      merged: count,
      dissolved: count,
      matched: nothing,
      notMatched: nothing,
    },
    CompactPreview: { converted: count, failed: count, remaining: count, waitingForSpace: count },
    ProxySweep: { orphans: count, bytes, temporaryFiles: count, configsGone: count },
    ProxyDeletion: {
      deleted: count,
      skippedReferenced: count,
      skippedChanged: count,
      missing: count,
      failed: count,
    },
    AssetPurge: {
      purged: count,
      skippedRestored: count,
      alreadyGone: count,
      proxyFilesDeleted: count,
      proxyFilesKept: count,
      proxyFilesFailed: count,
    },
  } satisfies { [K in Walked]: Presenter<ResultOf<K>> };
}

export function mainCounts() {
  return {
    TokenCleanup: 'deleted',
    WorkItemRetention: 'deleted',
    BurstDetection: 'checked',
    CompactPreview: 'converted',
    ProxySweep: 'orphans',
    ProxyDeletion: 'deleted',
    AssetPurge: 'purged',
  } satisfies { [K in Walked]: Fields<ResultOf<K>> };
}

export interface Info {
  label: string;
  text: string;
}

type Explain<R> = (t: TFunction, result: R) => string;

function explanations(): { [K in Walked]?: Explain<ResultOf<K>> } {
  return {
    BurstDetection: (t, { matched, notMatched }) =>
      t('workItems.results.BurstDetection.info', { matched, notMatched }),
  };
}

export function infoOf(t: TFunction, result: ResultOf<Walked>): Info | undefined {
  const explain = explanations()[result.kind] as Explain<ResultOf<Walked>> | undefined;
  return explain && { label: t('workItems.aboutResult'), text: explain(t, result) };
}

export function rowsOf(t: TFunction, result: ResultOf<Walked>) {
  return walk(t, result.kind, result);
}
