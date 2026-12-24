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

type Shown<Of extends Memory | null> = ShownMemory | Extract<Of, null>;

function burstQuery(api: ApiClient, burstId: string) {
  return queryOptions({
    queryKey: [...burstsKey(), burstId],
    queryFn: () => api.bursts.frames(burstId),
    gcTime: Infinity,
  });
}

function burstQueryOf(api: ApiClient, { burst }: Memory) {
  return burstQuery(api, (burst as NonNullable<Memory['burst']>).burstId);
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
    ? queryClient.getQueryData(burstQueryOf(api, memory).queryKey)
    : undefined;
  return shownOf(memory, loaded);
}

export function useShown<const Memories extends readonly (Memory | null)[]>(memories: Memories) {
  const { api } = useRouter().options.context;
  const burstIds = [...new Set(memories.flatMap((memory) => memory?.burst?.burstId ?? []))];
  const bursts = useQueries({
    queries: burstIds.map((burstId) => ({ ...burstQuery(api, burstId), enabled: false })),
  });
  const loaded = new Map<string | undefined, Memory[] | undefined>(
    burstIds.map((burstId, index) => [burstId, bursts[index]?.data]),
  );
  return memories.map((memory) => memory && shownOf(memory, loaded.get(memory.burst?.burstId))) as {
    [Index in keyof Memories]: Shown<Memories[Index]>;
  };
}

export function useFrames({ cover, frames }: ShownMemory) {
  const { api } = useRouter().options.context;
  const query = useQuery(burstQueryOf(api, cover));
  return { frames, loaded: query.data !== undefined, query };
}

export function beforeFrameHides(api: ApiClient, queryClient: QueryClient, { cover }: ShownMemory) {
  return queryClient.query({ ...burstQueryOf(api, cover), staleTime: 'static' });
}
