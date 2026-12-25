import { useMutation, useQueryClient } from '@tanstack/react-query';
import type { WorkItem } from '../../../api/admin/work-items';
import { openItem, type OpenFailures } from './open';
import { useAdminContext } from '../use-admin-context';

export function useOpen(show: (item: WorkItem) => void, failures: OpenFailures) {
  const { api } = useAdminContext();
  const queryClient = useQueryClient();
  const opening = useMutation({
    mutationFn: (id: string) => openItem(api, queryClient, id, failures),
    onSuccess: ({ item }) => {
      if (item) show(item);
    },
  });
  return {
    failure: opening.data?.failure,
    open: (id: string) => {
      opening.mutate(id);
    },
  };
}
