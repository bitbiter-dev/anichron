import { useInfiniteQuery, useQuery, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { isVisible, onVisibilityChange } from '../../shared/listen';
import { listQuery, liveQuery, merge } from './cache';

export function useStream() {
  const { api } = useRouter().options.context;
  const [cursor] =
    useInfiniteQuery({
      ...listQuery(api),
      select: ({ pages }) => pages.map(({ streamFrom }) => streamFrom),
    }).data ?? [];
  useQuery(liveQuery());
  const queryClient = useQueryClient();
  const visible = useSyncExternalStore(onVisibilityChange, isVisible);
  const lastEventId = useRef<string>(undefined);
  const [reconnecting, setReconnecting] = useState(false);
  const [gone, setGone] = useState(false);
  useEffect(() => {
    if (cursor === undefined || !visible) return;
    const controller = new AbortController();
    void api.workItems.follow(lastEventId.current ?? cursor, controller.signal, {
      event(id, item) {
        lastEventId.current = id;
        merge(queryClient, item);
      },
      reconnecting: setReconnecting,
      gone: () => {
        setGone(true);
      },
    });
    return () => {
      controller.abort();
      setReconnecting(false);
    };
  }, [api, queryClient, cursor, visible]);
  return { reconnecting, gone };
}
