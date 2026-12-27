import {
  loadView,
  memoryKind,
  pauseLabel,
  soundLabel,
  type stillOf,
  kindOf,
} from '../../shared/memory-kinds';
import { circleOf, liveOf, videoShown } from '../../shared/playback';
import type { ShownMemory } from './shown-memory';
import { leftSegments, type SegmentState, segmentState, type StoryState, type Turn } from './story';

export function storyView(state: StoryState, year: number, shown: ShownMemory) {
  const kind = memoryKind(state.kind);
  const { cover } = shown;
  const current = state.shown.indexOf(state.memory);
  return {
    shown,
    segments: state.shown.map((_, index) => segmentState(index, current, state.ended)),
    name: {
      kind: kind.name(cover),
      year,
      place: current + 1,
      count: state.shown.length,
    },
    pause: pauseLabel(state.paused),
    controls: state.held ? 'hidden' : 'visible',
    circle: circleOf({ ...state, pauses: kind.pauses }),
    ...loadView(kind, cover, state.load),
    image: kind.image(state.load),
    video: videoShown(state, cover),
    live: liveOf(state),
    duration: state.length,
    sound: {
      shown: kind.sound,
      label: soundLabel(state.muted),
    },
  } as const;
}

export function frozenTopOf(
  year: number,
  shown: ShownMemory,
  segments: SegmentState[],
  paused: boolean,
) {
  const live = memoryKind(kindOf(shown.cover)).liveButton;
  return { year, shown, live, segments, pause: pauseLabel(paused) };
}

export function leavingView(
  turn: Turn,
  year: number,
  shown: ShownMemory,
  still: ReturnType<typeof stillOf>,
) {
  return {
    ...frozenTopOf(year, shown, leftSegments(turn), turn.paused),
    direction: turn.direction,
    still,
  };
}
