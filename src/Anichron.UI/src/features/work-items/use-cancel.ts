import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { WorkItem } from '../../api/work-items';
import { actionFailure } from '../../shared/messages';
import { merge } from './cache';

export function useCancel(item: WorkItem) {
  const { api } = useRouter().options.context;
  const queryClient = useQueryClient();
  const mutation = useMutation({
    mutationFn: () => api.workItems.cancel(item.id),
    onSuccess: (cancelled) => {
      merge(queryClient, cancelled);
    },
  });
  return {
    ...mutation,
    failure: mutation.isError
      ? actionFailure(mutation.error, new Map(), 'workItems.cancelFailed')
      : undefined,
  };
}
