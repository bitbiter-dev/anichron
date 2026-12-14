import type { Sequence, Step } from '../../shared/viewer';
import type { Story } from './story';

type Crosses = (step: Step) => boolean;

export type StorySequence = Sequence & { crosses: Crosses };

export function storySequence(story: Story, holdPull: () => void): StorySequence {
  return {
    ...story,
    has: (step) => {
      const { before, upcoming } = story.state();
      return step === 'next' ? upcoming.length > 0 : before !== null;
    },
    crosses: (step) => story.state().across[step] !== null,
    close: () => {
      holdPull();
      story.close();
    },
    keysBlocked: () => story.state().details,
    keys: {
      ArrowLeft: [story.previous, story.previousGroup],
      ArrowRight: [story.next, story.nextGroup],
      ' ': [story.togglePause, undefined],
    },
  };
}

export function crossingOffset(x: number, crosses: Crosses) {
  return (crosses('next') ? Math.min(x, 0) : 0) + (crosses('previous') ? Math.max(x, 0) : 0);
}

export function barOpacity(x: number, width: number, crosses: Crosses) {
  return Math.max(1 - (2 * Math.abs(crossingOffset(x, crosses))) / width, 0);
}
