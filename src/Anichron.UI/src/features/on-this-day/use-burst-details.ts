import { useMemo } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { Memory } from '../../api/memories';
import { loadedFailure } from '../../shared/failure';
import { useBrowsing } from '../../shared/use-browsing';
import { framesShown } from './burst';
import { burstQuery } from './day';

export function useBurstDetails(cover: Memory, close: () => void) {
  const { api } = useRouter().options.context;
  const query = useQuery(burstQuery(api, cover));
  const frames = useMemo(() => framesShown(query.data) ?? [cover], [query.data, cover]);
  const browsing = useBrowsing(frames, 0, close);

  return {
    browsing,
    place: browsing.index + 1,
    count: frames.length,
    frame: frames[browsing.index] as Memory,
    loaded: query.data !== undefined,
    failure: loadedFailure(query, 'story.framesFailed'),
    retry: () => void query.refetch(),
  };
}
