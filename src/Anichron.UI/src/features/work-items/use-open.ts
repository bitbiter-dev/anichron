import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { ParseKeys } from 'i18next';
import type { WorkItem } from '../../api/work-items';
import { actionFailure } from '../../shared/messages';
import { merge } from './cache';

export interface OpenFailures {
  gone: ParseKeys;
  failed: ParseKeys;
}

function failureOf(
  data: WorkItem | null | undefined,
  error: Error | null,
  failures: OpenFailures,
): ParseKeys | undefined {
  if (data === null) return failures.gone;
  return error ? actionFailure(error, new Map(), failures.failed) : undefined;
}

export function useOpen(show: (item: WorkItem) => void, failures: OpenFailures) {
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
    failure: failureOf(opening.data, opening.error, failures),
    open: (id: string) => {
      opening.mutate(id);
    },
  };
}
