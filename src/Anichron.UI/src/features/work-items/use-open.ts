import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { WorkItem } from '../../api/work-items';
import { merge } from './cache';

export function useOpen(show: (item: WorkItem) => void) {
  const { api } = useRouter().options.context;
  const queryClient = useQueryClient();
  const opening = useMutation({
    mutationFn: (id: string) => api.workItems.get(id),
    onSuccess: (item) => {
      if (!item) return;
      merge(queryClient, item);
      show(item);
    },
  });
  return {
    data: opening.data,
    error: opening.error,
    open: (id: string) => {
      opening.mutate(id);
    },
  };
}
