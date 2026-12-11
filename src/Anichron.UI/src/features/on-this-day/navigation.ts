import type { Sequence } from '../../shared/viewer';
import type { Story } from './story';

export function storySequence(story: Story): Sequence {
  return {
    ...story,
    has: (step) => {
      const { before, upcoming } = story.state();
      return step === 'next' ? upcoming.length > 0 : before !== null;
    },
    crosses: (step) => {
      const { group, before, upcoming } = story.state();
      const neighbour = step === 'next' ? upcoming[0] : before;
      return (neighbour?.group ?? group) !== group;
    },
    keysBlocked: () => story.state().details,
    keys: {
      ArrowLeft: [story.previous, story.previousGroup],
      ArrowRight: [story.next, story.nextGroup],
      ' ': [story.togglePause, undefined],
    },
  };
}
