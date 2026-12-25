import { type InfiniteData, useInfiniteQuery, useQueryClient } from '@tanstack/react-query';
import { useCallback, useState, useSyncExternalStore } from 'react';
import type { WorkItemGroup, WorkItemPage } from '../../../api/admin/work-items';
import { earliest, listQuery } from './cache';
import { createStream } from './stream';
import { useAdminContext } from '../use-admin-context';

function firstStreamFrom({ pages }: InfiniteData<WorkItemPage>) {
  return pages.map(({ streamFrom }) => streamFrom)[0];
}

function useStreamFrom(group: WorkItemGroup) {
  const { api } = useAdminContext();
  return useInfiniteQuery({ ...listQuery(api, group), select: firstStreamFrom }).data;
}

export function useStream() {
  const { api } = useAdminContext();
  const cursor = earliest(useStreamFrom('Active'), useStreamFrom('Finished'));
  const queryClient = useQueryClient();
  const [stream] = useState(() => createStream(api.workItems, queryClient));
  const subscribe = useCallback(
    (listener: () => void) => stream.subscribe(cursor, listener),
    [stream, cursor],
  );
  return useSyncExternalStore(subscribe, stream.state);
}
