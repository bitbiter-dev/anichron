import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { ParseKeys } from 'i18next';
import { useState } from 'react';
import type { QueueableWorkKind } from '../../api/work-items';
import { failureMessage } from '../../shared/failure';
import { actionFailure } from '../../shared/messages';
import { merge } from './cache';

function confirms() {
  return {
    Crawl: 'workItems.queue.confirm.Crawl',
    BurstDetection: 'workItems.queue.confirm.BurstDetection',
    CompactPreview: 'workItems.queue.confirm.CompactPreview',
  } as const satisfies Record<QueueableWorkKind, ParseKeys>;
}

function firstKind(): QueueableWorkKind {
  return 'Crawl';
}

function configsKey() {
  return ['admin', 'storage-configs'] as const;
}

export function useQueue() {
  const { api } = useRouter().options.context;
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const [kind, setKind] = useState(firstKind);
  const [configId, setConfigId] = useState<string | null>(null);
  const [shown, setShown] = useState<string | null>(null);

  const configs = useQuery({
    queryKey: configsKey(),
    queryFn: ({ signal }) => api.storageConfigs.listActive(signal),
    enabled: open,
  });

  const mutation = useMutation({
    mutationFn: (target: { kind: QueueableWorkKind; configId: string }) =>
      api.workItems.queue(target.kind, target.configId),
    onSuccess: (queued) => {
      if (!queued) {
        setConfigId(null);
        void queryClient.invalidateQueries({ queryKey: configsKey() });
        return;
      }
      merge(queryClient, queued.item);
      if (queued.created) close();
    },
  });

  function close() {
    mutation.reset();
    setKind(firstKind());
    setConfigId(null);
    setOpen(false);
  }

  const coalesced = mutation.data?.created === false ? mutation.data.item : undefined;
  const unserved = configs.data?.find((c) => c.id === configId)?.served === false;

  function notice(): ParseKeys | undefined {
    if (mutation.isError) return actionFailure(mutation.error, new Map(), 'workItems.queue.failed');
    if (mutation.data === null) return 'workItems.queue.gone';
    if (coalesced) return 'workItems.queue.alreadyQueued';
    return unserved ? 'workItems.queue.unserved' : undefined;
  }

  function configsFailure(): ParseKeys | undefined {
    return configs.isError
      ? failureMessage(configs.error, 'workItems.queue.configsFailed')
      : undefined;
  }

  function show(id: string) {
    setShown(id);
    close();
  }

  function action() {
    if (coalesced)
      return {
        label: 'workItems.queue.show',
        run: () => {
          show(coalesced.id);
        },
        isDisabled: false,
      } as const;
    const label = confirms()[kind];
    if (configId === null) return { label, isDisabled: true, run: () => undefined } as const;
    return {
      label,
      isDisabled: mutation.isPending,
      run: () => {
        mutation.mutate({ kind, configId });
      },
    } as const;
  }

  return {
    open,
    start: () => {
      setShown(null);
      setOpen(true);
    },
    close,
    kinds: Object.keys(confirms()) as QueueableWorkKind[],
    kind,
    chooseKind: (value: string) => {
      mutation.reset();
      setKind(value as QueueableWorkKind);
    },
    configs: configs.data ?? [],
    configsFailure: configsFailure(),
    retryConfigs: () => {
      void configs.refetch();
    },
    noConfigs: configs.data?.length === 0,
    configId,
    chooseConfig: (value: string) => {
      mutation.reset();
      setConfigId(value);
    },
    action: action(),
    notice: notice(),
    failed: mutation.isError,
    shown,
  };
}

export type QueueScreen = ReturnType<typeof useQueue>;
