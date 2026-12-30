import type { TFunction } from 'i18next';
import { Activity, type LucideIcon, Pause, Unplug } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import type { WorkItem } from '../../../api/admin/work-items';
import type { Worker } from '../../../api/admin/workers';
import { loadFailure } from '../../../shared/failure';
import { useOpen } from './use-open';
import { stateOf, type WorkerState, workerStates } from './worker-state';
import { proxyDiskWarning } from '../proxy-disk';
import { useWorkersQuery } from '../use-workers-query';
import { instantOf, kindLabel } from './view';

interface WorkerLook {
  Icon: LucideIcon;
  sleeping?: true;
  title?: string;
  badge?: string;
}

function looks(): Record<WorkerState, WorkerLook> {
  return {
    working: {
      Icon: Activity,
      title: 'motion-safe:animate-pulse motion-reduce:text-accent-on-backdrop',
    },
    idle: { Icon: Pause, sleeping: true },
    offline: { Icon: Unplug, badge: 'text-fg-muted' },
  };
}

function labelOf(t: TFunction, { kind, ownerName }: NonNullable<Worker['abandoned']>) {
  return ownerName === null
    ? t(kindLabel(kind))
    : t('workItems.workers.itemFor', { kind: t(kindLabel(kind)), owner: ownerName });
}

function itemOf(t: TFunction, current: NonNullable<Worker['current']>) {
  return { id: current.id, label: labelOf(t, current) };
}

function abandonedOf(t: TFunction, abandoned: NonNullable<Worker['abandoned']>) {
  return t('workItems.workers.abandoned', { item: labelOf(t, abandoned) });
}

function rowOf(t: TFunction, worker: Worker) {
  const state = stateOf(worker);
  return {
    name: worker.name,
    state,
    look: looks()[state],
    label: t(`workItems.workers.states.${state}`),
    current: worker.current && itemOf(t, worker.current),
    abandoned: worker.abandoned && abandonedOf(t, worker.abandoned),
    serves: worker.servedUser ?? t('workItems.workers.allUsers'),
    lastSeen: state === 'offline' ? instantOf(t, worker.lastSeenAt) : undefined,
  };
}

function sorted(rows: ReturnType<typeof rowOf>[]) {
  const order: readonly WorkerState[] = workerStates();
  return rows.toSorted((row, other) => order.indexOf(row.state) - order.indexOf(other.state));
}

export function useWorkers(show: (item: WorkItem) => void) {
  const { t } = useTranslation();
  const workers = useWorkersQuery();
  const opening = useOpen(show, {
    gone: 'workItems.workers.gone',
    failed: 'workItems.workers.openFailed',
  });
  const reported = workers.data ?? [];
  const rows = sorted(reported.map((worker) => rowOf(t, worker)));
  return {
    rows,
    total: workers.data?.length,
    warning: proxyDiskWarning(t, reported),
    empty: workers.data?.length === 0,
    failure: loadFailure(workers.error, 'workItems.workers.failed') ?? opening.failure,
    open: opening.open,
  };
}

export type WorkersScreen = ReturnType<typeof useWorkers>;
export type WorkerRow = WorkersScreen['rows'][number];
