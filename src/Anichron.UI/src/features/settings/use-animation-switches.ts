import { useRouter } from '@tanstack/react-router';
import { plays } from '../../shared/animations';
import { reducesMotion } from '../../shared/reduced-motion';
import { useSignedInUser } from '../../shared/use-user';

export type Effect = 'opening' | 'yearChange' | 'reactions';

function switches() {
  return {
    opening: { setting: 'storyOpeningEnabled', notSaved: 'settings.animations.openingNotSaved' },
    yearChange: {
      setting: 'storyYearChangeEnabled',
      notSaved: 'settings.animations.yearChangeNotSaved',
    },
    reactions: {
      setting: 'storyReactionsEnabled',
      notSaved: 'settings.animations.reactionsNotSaved',
    },
  } as const;
}

export function useAnimationsSummary() {
  const user = useSignedInUser();
  const chosen = Object.values(switches()).map(({ setting }) => user[setting]);
  if (chosen.every(Boolean)) return 'settings.animations.on';
  return chosen.some(Boolean) ? 'settings.animations.some' : 'settings.animations.off';
}

export function useAnimationSwitch(effect: Effect, play: (effect: Effect, plays: boolean) => void) {
  const { settings } = useRouter().options.context;
  const { setting, notSaved } = switches()[effect];
  const enabled = useSignedInUser()[setting];
  return {
    isSelected: enabled,
    isDisabled: reducesMotion(),
    onChange: (chosen: boolean) => {
      play(effect, plays(chosen));
      void settings.choose(setting, chosen, notSaved);
    },
    replay: () => {
      play(effect, plays(enabled));
    },
  };
}
