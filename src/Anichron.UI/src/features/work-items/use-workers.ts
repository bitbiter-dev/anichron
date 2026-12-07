import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { ParseKeys, TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import type { WorkItem } from '../../api/work-items';
import type { Worker } from '../../api/workers';
import { loadFailure } from '../../shared/failure';
import { actionFailure } from '../../shared/messages';
import { merge } from './cache';
import { instantOf, kindLabel } from './view';

function refetchEvery() {
  return 15_000;
}

function states() {
  return ['working', 'idle', 'offline'] as const;
}

export type WorkerState = ReturnType<typeof states>[number];

function stateOf(worker: Worker): WorkerState {
  if (worker.current) return 'working';
  return worker.running ? 'idle' : 'offline';
}

function itemOf(t: TFunction, { id, kind, ownerName }: NonNullable<Worker['current']>) {
  const label =
    ownerName === null
      ? t(kindLabel(kind))
      : t('workItems.workers.itemFor', { kind: t(kindLabel(kind)), owner: ownerName });
  return { id, label };
}

function rowOf(t: TFunction, worker: Worker) {
  const state = stateOf(worker);
  return {
    name: worker.name,
    state,
    sleeping: state === 'idle',
    label: t(`workItems.workers.states.${state}`),
    current: worker.current && itemOf(t, worker.current),
    serves: worker.servedUser ?? t('workItems.workers.allUsers'),
    lastSeen: state === 'offline' ? instantOf(t, worker.lastSeenAt) : undefined,
  };
}

function sorted(rows: ReturnType<typeof rowOf>[]) {
  const order: readonly WorkerState[] = states();
  return rows.toSorted((row, other) => order.indexOf(row.state) - order.indexOf(other.state));
}

function headingOf(t: TFunction, rows: ReturnType<typeof rowOf>[]) {
  const counts = states()
    .map((state) => ({ state, count: rows.filter((row) => row.state === state).length }))
    .filter(({ count }) => count > 0)
    .map(({ state, count }) => t(`workItems.workers.counts.${state}`, { count }));
  return counts.length === 0
    ? t('workItems.workers.title')
    : t('workItems.workers.counted', {
        counts,
        formatParams: { counts: { type: 'unit', style: 'short' } },
      });
}

function openFailure(opening: {
  data: WorkItem | null | undefined;
  error: Error | null;
}): ParseKeys | undefined {
  if (opening.data === null) return 'workItems.workers.gone';
  return opening.error
    ? actionFailure(opening.error, new Map(), 'workItems.workers.openFailed')
    : undefined;
}

export function useWorkers(show: (item: WorkItem) => void) {
  const { api } = useRouter().options.context;
  const queryClient = useQueryClient();
  const { t } = useTranslation();
  const workers = useQuery({
    // Stryker disable next-line ArrayDeclaration,StringLiteral
    queryKey: ['admin', 'workers'],
    queryFn: ({ signal }) => api.workers.list(signal),
    refetchInterval: refetchEvery(),
  });
  const opening = useMutation({
    mutationFn: (id: string) => api.workItems.get(id),
    onSuccess: (item) => {
      if (!item) return;
      merge(queryClient, item);
      show(item);
    },
  });
  const rows = sorted((workers.data ?? []).map((worker) => rowOf(t, worker)));
  return {
    rows,
    heading: headingOf(t, rows),
    empty: workers.data?.length === 0,
    failure: loadFailure(workers.error, 'workItems.workers.failed') ?? openFailure(opening),
    open: (id: string) => {
      opening.mutate(id);
    },
  };
}

export type WorkersScreen = ReturnType<typeof useWorkers>;
export type WorkerRow = WorkersScreen['rows'][number];
