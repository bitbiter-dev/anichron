import type { Memory } from '../../api/memories';
import { loadedFailure } from '../../shared/failure';
import { useBrowsing } from '../../shared/use-browsing';
import { type ShownMemory, useFrames } from './shown-memory';

export function useBurstDetails(shown: ShownMemory, close: () => void) {
  const { frames, loaded, query } = useFrames(shown);
  const browsing = useBrowsing(frames, 0, close);

  return {
    browsing,
    place: browsing.index + 1,
    count: frames.length,
    frame: frames[browsing.index] as Memory,
    loaded,
    failure: loadedFailure(query, 'story.framesFailed'),
    retry: () => void query.refetch(),
  };
}
