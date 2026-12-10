import type { YearGroup } from '../../api/flashbacks';
import type { Memory } from '../../api/memories';
import {
  loadView,
  memoryKind,
  pauseLabel,
  soundLabel,
  type stillOf,
  kindOf,
} from '../../shared/memory-kinds';
import { circleOf, liveOf, videoShown } from '../../shared/playback';
import { leftSegments, segmentState, type StoryState, type Turn } from './story';

export function storyView(state: StoryState, group: YearGroup) {
  const kind = memoryKind(state.kind);
  const memory = group.memories[state.memory] as Memory;
  const current = state.shown.indexOf(state.memory);
  return {
    memory,
    segments: state.shown.map((_, index) => segmentState(index, current, state.ended)),
    name: {
      kind: kind.name(memory),
      year: group.year,
      place: current + 1,
      count: state.shown.length,
    },
    pause: pauseLabel(state.paused),
    controls: state.held ? 'hidden' : 'visible',
    circle: circleOf({ ...state, pauses: kind.pauses }),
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

export function leavingView(turn: Turn, group: YearGroup, still: ReturnType<typeof stillOf>) {
  const memory = group.memories[turn.from.memory] as Memory;
  return {
    direction: turn.direction,
    year: group.year,
    memory,
    live: memoryKind(kindOf(memory)).liveButton,
    still,
    segments: leftSegments(turn),
  };
}
