import type { Sequence } from '../../shared/viewer';
import type { Story } from './story';

export function storySequence(story: Story): Sequence {
  return {
    ...story,
    has: (step) => {
      const { before, upcoming } = story.state();
      return step === 'next' ? upcoming.length > 0 : before !== null;
    },
    crosses: (step) => story.state().across[step] !== null,
    keysBlocked: () => story.state().details,
    keys: {
      ArrowLeft: [story.previous, story.previousGroup],
      ArrowRight: [story.next, story.nextGroup],
      ' ': [story.togglePause, undefined],
    },
  };
}
