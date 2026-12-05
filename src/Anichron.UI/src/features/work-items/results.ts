import type { TFunction } from 'i18next';
import type { components } from '../../api/generated/v1';
import type { WorkItem } from '../../api/work-items';
import { workItemTimeFormat } from './view';

export type WorkResult = NonNullable<WorkItem['result']>;
export type Kind = WorkResult['kind'];
export type ResultOf<K extends Kind> = Extract<WorkResult, { kind: K }>;
type MissingFileSkip = NonNullable<components['schemas']['MissingFileSkip']>;

type Fields<R> = Exclude<keyof R, 'kind'> & string;
type Paths<R> = {
  [F in Fields<R>]: NonNullable<R[F]> extends Record<string, unknown>
    ? `${F}.title` | `${F}.${Fields<NonNullable<R[F]>>}`
    : F;
}[Fields<R>];
type ResultKey = { [K in Kind]: `workItems.results.${K}.${Paths<ResultOf<K>>}` }[Kind];

export interface Row {
  label: string;
  value: string;
}

export interface Group {
  title: string;
  rows: Row[];
}

export interface Shown {
  rows: Row[];
  groups: Group[];
}

type Present<T> = (t: TFunction, key: string, value: T) => Shown;
type Presenter<R> = { [F in Fields<R>]-?: Present<R[F]> };
type Untyped = Record<string, Present<never>>;

function nothing(): Shown {
  return { rows: [], groups: [] };
}

function row(t: TFunction, key: string, value: string): Shown {
  return { rows: [{ label: t(key as ResultKey), value }], groups: [] };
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

function missingFileSkip(t: TFunction, key: string, value: MissingFileSkip | null) {
  return value === null
    ? nothing()
    : row(t, key, t(`workItems.results.enums.MissingFileSkip.${value}`));
}

function group<R extends object>(presenter: Presenter<R>): Present<R | null> {
  return (t, key, value) =>
    value === null
      ? nothing()
      : {
          rows: [],
          groups: [
            {
              title: t(`${key}.title` as ResultKey),
              rows: walk(t, key, presenter, value).rows,
            },
          ],
        };
}

function walk(t: TFunction, prefix: string, presenter: object, value: object): Shown {
  const fields = value as Record<string, never>;
  const parts = Object.entries(presenter as Untyped).map(([field, present]) =>
    present(t, `${prefix}.${field}`, fields[field] as never),
  );
  return {
    rows: parts.flatMap((part) => part.rows),
    groups: parts.flatMap((part) => part.groups),
  };
}

function presenters() {
  return {
    TokenCleanup: { deleted: count },
    WorkItemRetention: { deleted: count, finishedBefore: instant, workersForgotten: count },
    Crawl: {
      found: count,
      processed: count,
      failed: count,
      ingested: count,
      skippedUnsupported: count,
      skippedLinks: count,
      skippedFailing: count,
      duplicates: group({ copiesWithin: count, pairsAcross: count }),
      reconciliation: group({
        softDeleted: count,
        autoRestored: count,
        skippedBecause: missingFileSkip,
      }),
    },
    BurstDetection: {
      checked: count,
      created: count,
      merged: count,
      dissolved: count,
      matched: count,
      notMatched: count,
    },
    CompactPreview: { converted: count, failed: count, remaining: count },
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
  } satisfies { [K in Kind]: Presenter<ResultOf<K>> };
}

export function resultOf(t: TFunction, result: WorkResult | null) {
  return result === null
    ? null
    : walk(t, `workItems.results.${result.kind}`, presenters()[result.kind], result);
}
