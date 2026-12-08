import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { ParseKeys } from 'i18next';
import { useState } from 'react';
import { storageConfigsKey, storageConfigsQuery } from '../../api/storage-configs';
import type { QueueableWorkKind, WorkItem } from '../../api/work-items';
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

export function useQueue(show: (item: WorkItem) => void) {
  const { api } = useRouter().options.context;
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const [kind, setKind] = useState(firstKind);
  const [configId, setConfigId] = useState<string | null>(null);

  const configs = useQuery({
    ...storageConfigsQuery(api.storageConfigs),
    // Stryker disable next-line OptionalChaining,ArrayDeclaration
    select: (all) => all?.filter((config) => !config.isDisabled) ?? [],
    enabled: open,
  });

  const mutation = useMutation({
    mutationFn: (target: { kind: QueueableWorkKind; configId: string }) =>
      api.workItems.queue(target.kind, target.configId),
    onSuccess: (queued) => {
      if (!queued) {
        setConfigId(null);
        void queryClient.invalidateQueries({ queryKey: storageConfigsKey() });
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

  function action() {
    if (coalesced)
      return {
        label: 'workItems.queue.show',
        run: () => {
          show(coalesced);
          close();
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
  };
}

export type QueueScreen = ReturnType<typeof useQueue>;
