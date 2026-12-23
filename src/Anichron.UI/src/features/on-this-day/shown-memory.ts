import { queryOptions, useQueries, useQuery, type QueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { ApiClient } from '../../api/client';
import type { Memory } from '../../api/memories';
import { burstsKey } from '../../shared/memory-queries';

export interface ShownMemory {
  key: string;
  cover: Memory;
  frames: readonly Memory[];
  count: number;
}

function burstQuery(api: ApiClient, { burst }: Memory) {
  const { burstId } = burst as NonNullable<Memory['burst']>;
  return queryOptions({
    queryKey: [...burstsKey(), burstId],
    queryFn: () => api.bursts.frames(burstId),
    gcTime: Infinity,
  });
}

function countToOpen(count: number) {
  return count > 1 ? count : 0;
}

function shownOf(memory: Memory, loaded: readonly Memory[] | undefined): ShownMemory {
  const frames = loaded?.filter(({ interaction }) => !interaction.hidden) ?? [];
  const cover = frames[0];
  if (!cover) {
    const count = countToOpen(memory.burst?.count ?? 0);
    return { key: memory.id, cover: memory, frames: [memory], count };
  }
  return { key: memory.id, cover, frames, count: countToOpen(frames.length) };
}

export function shownNow(api: ApiClient, queryClient: QueryClient, memory: Memory) {
  const loaded = memory.burst
    ? queryClient.getQueryData(burstQuery(api, memory).queryKey)
    : undefined;
  return shownOf(memory, loaded);
}

export function useShown(memory: Memory): ShownMemory;
export function useShown(memory: Memory | null): ShownMemory | null;
export function useShown(memory: Memory | null) {
  const { api } = useRouter().options.context;
  const bursts = useQueries({
    queries: (memory?.burst ? [memory] : []).map((ofBurst) => ({
      ...burstQuery(api, ofBurst),
      enabled: false,
    })),
  });
  return memory && shownOf(memory, bursts[0]?.data);
}

export function useFrames({ cover, frames }: ShownMemory) {
  const { api } = useRouter().options.context;
  const query = useQuery(burstQuery(api, cover));
  return { frames, loaded: query.data !== undefined, query };
}

export function beforeFrameHides(api: ApiClient, queryClient: QueryClient, { cover }: ShownMemory) {
  return queryClient.query({ ...burstQuery(api, cover), staleTime: 'static' });
}
