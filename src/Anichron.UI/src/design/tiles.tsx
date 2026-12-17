import type { MemoryMedia } from '../api/memories';
import type { Selecting } from '../shared/use-selecting';

export const tileMemory: MemoryMedia = {
  id: 'design-tile',
  mediaType: 'Image',
  width: 4,
  height: 3,
  blurhash: 'LEHV6nWB2yk8pyo0adR*.7kCMdnj',
  proxies: { thumbnail: null, preview: null, video: null },
  livePhotoVideoUrl: null,
};

export function stillSelecting(selecting: boolean, selected: boolean, count = 0) {
  const none = () => undefined;
  return {
    select: { selecting, count, isSelected: () => selected },
    drag: { pressStart: none, hold: none, press: () => none, claimed: () => true },
    selectAll: { key: none },
    press: none,
  } as unknown as Selecting;
}
