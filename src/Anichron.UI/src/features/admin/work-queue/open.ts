import type { QueryClient } from '@tanstack/react-query';
import type { ParseKeys } from 'i18next';
import type { AdminClient } from '../../../api/admin/client';
import type { WorkItem } from '../../../api/admin/work-items';
import { actionFailure } from '../../../shared/messages';
import { merge } from './cache';

export interface OpenFailures {
  gone: ParseKeys;
  failed: ParseKeys;
}

export interface Opened {
  item: WorkItem | null;
  failure: ParseKeys | undefined;
}

export async function openItem(
  api: AdminClient,
  queryClient: QueryClient,
  id: string,
  failures: OpenFailures,
): Promise<Opened> {
  try {
    const item = await api.workItems.get(id);
    if (!item) return { item, failure: failures.gone };
    merge(queryClient, item);
    return { item, failure: undefined };
  } catch (error) {
    return { item: null, failure: actionFailure(error, failures.failed) };
  }
}

export function linkedItem(api: AdminClient, queryClient: QueryClient, id: string) {
  return openItem(api, queryClient, id, {
    gone: 'workItems.link.gone',
    failed: 'workItems.link.failed',
  });
}
