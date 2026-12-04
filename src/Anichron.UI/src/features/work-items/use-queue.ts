import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { ParseKeys } from 'i18next';
import { useState } from 'react';
import type { QueueableWorkKind } from '../../api/work-items';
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
  const [configId, setConfigId] = useState('');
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
        setConfigId('');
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
    setConfigId('');
    setOpen(false);
  }

  const coalesced = mutation.data?.created === false ? mutation.data.item : undefined;
  const unserved = configs.data?.find((c) => c.id === configId)?.served === false;

  function notice(): ParseKeys | undefined {
    if (mutation.isError) return 'workItems.queue.failed';
    if (mutation.data === null) return 'workItems.queue.gone';
    if (coalesced) return 'workItems.queue.alreadyQueued';
    return unserved ? 'workItems.queue.unserved' : undefined;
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
    noConfigs: configs.data?.length === 0,
    configId,
    chooseConfig: (value: string) => {
      mutation.reset();
      setConfigId(value);
    },
    confirm: confirms()[kind],
    canQueue: !mutation.isPending && configId !== '',
    queue: () => {
      mutation.mutate({ kind, configId });
    },
    notice: notice(),
    failed: mutation.isError,
    coalesced,
    shown,
    show: (id: string) => {
      setShown(id);
      close();
    },
  };
}

export type QueueScreen = ReturnType<typeof useQueue>;
