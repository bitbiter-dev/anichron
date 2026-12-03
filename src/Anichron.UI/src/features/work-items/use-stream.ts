import { useInfiniteQuery, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useCallback, useState, useSyncExternalStore } from 'react';
import { listQuery } from './cache';
import { createStream } from './stream';

export function useStream() {
  const { api } = useRouter().options.context;
  const [cursor] =
    useInfiniteQuery({
      ...listQuery(api),
      select: ({ pages }) => pages.map(({ streamFrom }) => streamFrom),
    }).data ?? [];
  const queryClient = useQueryClient();
  const [stream] = useState(() => createStream(api.workItems, queryClient));
  const subscribe = useCallback(
    (listener: () => void) => stream.subscribe(cursor, listener),
    [stream, cursor],
  );
  return useSyncExternalStore(subscribe, stream.state);
}
