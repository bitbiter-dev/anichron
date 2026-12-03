import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useRouter } from '@tanstack/react-router';
import type { StorageConfig } from '../../api/storage-configs';
import type { QueueableWorkKind, WorkItem } from '../../api/work-items';
import { merge } from './cache';

export interface QueueHook {
  open: boolean;
  setOpen: (value: boolean) => void;
  configs: StorageConfig[];
  queue: (kind: QueueableWorkKind, storageConfigId: string) => void;
  isPending: boolean;
  failed: boolean;
}

export function useQueue(): QueueHook {
  const { api } = useRouter().options.context;
  const queryClient = useQueryClient();
  const [open, _setOpen] = useState(false);

  const configs = useQuery({
    queryKey: ['admin', 'storage-configs'],
    queryFn: ({ signal }) => api.storageConfigs.listActive(signal),
    enabled: open,
  });

  const mutation = useMutation({
    mutationFn: ({ kind, storageConfigId }: { kind: QueueableWorkKind; storageConfigId: string }) =>
      api.workItems.queue(kind, storageConfigId),
    onSuccess: (item: WorkItem) => {
      merge(queryClient, item);
      _setOpen(false);
    },
  });

  function setOpen(value: boolean) {
    if (!value) mutation.reset();
    _setOpen(value);
  }

  return {
    open,
    setOpen,
    configs: configs.data ?? [],
    queue: (kind, storageConfigId) => {
      mutation.mutate({ kind, storageConfigId });
    },
    isPending: mutation.isPending,
    failed: mutation.isError,
  };
}
