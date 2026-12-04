import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { ParseKeys, TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import type { Worker } from '../../api/workers';
import { failureMessage } from '../../shared/failure';
import { instantOf } from './view';

function refetchEvery() {
  return 15_000;
}

function rowOf(t: TFunction, worker: Worker) {
  return {
    name: worker.name,
    running: worker.running,
    state: worker.running ? t('workItems.workers.running') : t('workItems.workers.notRunning'),
    serves: worker.servedUser ?? t('workItems.workers.allUsers'),
    started: instantOf(t, worker.startedAt),
    lastSeen: instantOf(t, worker.lastSeenAt),
  };
}

function failureOf({ error }: { error: Error | null }): ParseKeys | undefined {
  return error ? failureMessage(error, 'workItems.workers.failed') : undefined;
}

export function useWorkers() {
  const { api } = useRouter().options.context;
  const { t } = useTranslation();
  const workers = useQuery({
    // Stryker disable next-line ArrayDeclaration,StringLiteral
    queryKey: ['admin', 'workers'],
    queryFn: ({ signal }) => api.workers.list(signal),
    refetchInterval: refetchEvery(),
  });
  return {
    rows: (workers.data ?? []).map((worker) => rowOf(t, worker)),
    empty: workers.data?.length === 0,
    failure: failureOf(workers),
  };
}

export type WorkersScreen = ReturnType<typeof useWorkers>;
export type WorkerRow = WorkersScreen['rows'][number];
