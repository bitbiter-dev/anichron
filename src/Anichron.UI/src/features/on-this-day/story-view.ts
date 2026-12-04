import type { YearGroup } from '../../api/flashbacks';
import type { Memory } from '../../api/memories';
import { loadView, memoryKind, pauseLabel, soundLabel } from '../../shared/memory-kinds';
import { circleOf, liveOf, videoShown } from '../../shared/playback';
import { kindInStory, type StoryState } from './story';

export function storyView(state: StoryState, group: YearGroup) {
  const kind = memoryKind(state.kind);
  const memory = group.memories[state.memory] as Memory;
  const segments = { count: state.shown.length, current: state.shown.indexOf(state.memory) };
  return {
    memory,
    segments,
    name: {
      kind: kind.name(memory),
      year: group.year,
      place: segments.current + 1,
      count: segments.count,
    },
    pause: pauseLabel(state.paused),
    controls: state.held ? 'hidden' : 'visible',
    circle: circleOf({ ...state, pauses: kindInStory(state.kind).middle === 'pause' }),
    ...loadView(kind, memory, state.load),
    image: kind.image(state.load),
    video: videoShown(state, memory),
    live: liveOf(state),
    duration: state.length,
    sound: {
      shown: kind.sound,
      label: soundLabel(state.muted),
    },
  } as const;
}
