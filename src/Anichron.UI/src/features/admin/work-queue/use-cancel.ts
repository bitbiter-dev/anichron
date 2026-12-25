import { useMutation, useQueryClient } from '@tanstack/react-query';
import type { WorkItem } from '../../../api/admin/work-items';
import { actionFailure } from '../../../shared/messages';
import { merge } from './cache';
import { useAdminContext } from '../use-admin-context';

export function useCancel(item: WorkItem) {
  const { api } = useAdminContext();
  const queryClient = useQueryClient();
  const mutation = useMutation({
    mutationFn: () => api.workItems.cancel(item.id),
    onSuccess: (cancelled) => {
      merge(queryClient, cancelled);
    },
  });
  return {
    ...mutation,
    failure: mutation.isError ? actionFailure(mutation.error, 'workItems.cancelFailed') : undefined,
  };
}
